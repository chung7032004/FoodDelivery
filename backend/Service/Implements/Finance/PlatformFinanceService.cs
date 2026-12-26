using FoodDelivery.Common;
using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Finance;

/// <summary>
/// Dịch vụ quản trị Quỹ Nền tảng chung và công nợ COD Shipper dành cho tất cả tài khoản Admin.
/// Mọi thao tác đổi biểu phí, rút quỹ hoặc xác nhận thu nợ COD đều lưu PerformedByAdminId.
/// </summary>
public sealed class PlatformFinanceService : IPlatformFinanceService
{
    private readonly FoodContext _context;
    private readonly IPlatformWalletRepository _platformWalletRepository;
    private readonly IOrderSettlementService _orderSettlementService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IWalletService? _walletService;

    public PlatformFinanceService(
        FoodContext context,
        IPlatformWalletRepository platformWalletRepository,
        IOrderSettlementService orderSettlementService,
        IUnitOfWork unitOfWork,
        IWalletService? walletService = null)
    {
        _context = context;
        _platformWalletRepository = platformWalletRepository;
        _orderSettlementService = orderSettlementService;
        _unitOfWork = unitOfWork;
        _walletService = walletService;
    }

    public async Task<Result<PlatformFinanceSummaryDto>> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var aggregates = await _platformWalletRepository.GetSettlementAggregatesAsync(cancellationToken);
        var unsettledCompletedCount = await _platformWalletRepository.CountUnsettledCompletedOrdersAsync(cancellationToken);

        var shipperBalances = await _context.Shippers
            .AsNoTracking()
            .Where(s => s.Status == ShipperStatus.Approved)
            .Select(s => _context.Wallets
                .Where(w => w.UserId == s.UserId)
                .Select(w => (decimal?)w.Balance)
                .FirstOrDefault() ?? 0m)
            .ToListAsync(cancellationToken);

        var debtShippers = shipperBalances.Where(b => b < 0m).ToList();
        var totalShipperCodDebt = debtShippers.Sum(b => -b);

        string? updatedByAdminName = null;
        if (treasury.UpdatedByAdminId.HasValue)
        {
            updatedByAdminName = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == treasury.UpdatedByAdminId.Value)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return Result<PlatformFinanceSummaryDto>.Success(new PlatformFinanceSummaryDto(
            WalletId: treasury.Id,
            WalletCode: treasury.Code,
            Balance: treasury.Balance,
            TotalRestaurantCommission: treasury.TotalRestaurantCommission,
            TotalShipperCommission: treasury.TotalShipperCommission,
            TotalPlatformFee: treasury.TotalPlatformFee,
            TotalVoucherSubsidy: treasury.TotalVoucherSubsidy,
            TotalWithdrawn: treasury.TotalWithdrawn,
            TotalSettledGmv: aggregates.TotalGmv,
            TotalRestaurantNetPayout: aggregates.TotalRestaurantPayout,
            TotalShipperNetPayout: aggregates.TotalShipperPayout,
            TotalPlatformNetRevenue: aggregates.TotalPlatformNet,
            SettledOrderCount: aggregates.Count,
            UnsettledCompletedOrderCount: unsettledCompletedCount,
            RestaurantCommissionRate: treasury.RestaurantCommissionRate,
            ShipperCommissionRate: treasury.ShipperCommissionRate,
            PlatformFeePerOrder: treasury.PlatformFeePerOrder,
            ShipperCodCreditLimit: treasury.ShipperCodCreditLimit,
            TotalShipperCodDebt: totalShipperCodDebt,
            DebtShipperCount: debtShippers.Count,
            UpdatedAt: new DateTimeOffset(DateTime.SpecifyKind(treasury.UpdatedAt, DateTimeKind.Utc)),
            UpdatedByAdminId: treasury.UpdatedByAdminId,
            UpdatedByAdminName: updatedByAdminName));
    }

    public async Task<Result<PagedResponse<PlatformTransactionDto>>> GetTransactionsAsync(
        int page = 1,
        int pageSize = 20,
        PlatformTransactionType? type = null,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var (totalCount, records) = await _platformWalletRepository.GetTransactionsAsync(
            treasury.Id,
            page,
            pageSize,
            type,
            cancellationToken);

        var items = records.Select(t => new PlatformTransactionDto(
            Id: t.Id,
            OrderId: t.OrderId,
            OrderCode: t.OrderCode,
            Type: t.Type.ToString(),
            Amount: t.Amount,
            BalanceAfter: t.BalanceAfter,
            Description: t.Description,
            PerformedByAdminId: t.PerformedByAdminId,
            PerformedByAdminName: t.PerformedByAdmin?.FullName,
            CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(t.CreatedAt, DateTimeKind.Utc)))).ToList();

        return Result<PagedResponse<PlatformTransactionDto>>.Success(new PagedResponse<PlatformTransactionDto>(
            Data: items,
            Meta: new PaginationMeta(
                Page: page,
                PageSize: items.Count,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize))));
    }

    public async Task<Result<PagedResponse<OrderSettlementDto>>> GetSettlementsAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (totalCount, records) = await _platformWalletRepository.GetSettlementsAsync(page, pageSize, cancellationToken);
        var items = records.Select(OrderSettlementService.MapToDto).ToList();

        return Result<PagedResponse<OrderSettlementDto>>.Success(new PagedResponse<OrderSettlementDto>(
            Data: items,
            Meta: new PaginationMeta(
                Page: page,
                PageSize: items.Count,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize))));
    }

    public async Task<Result<PlatformFinanceSummaryDto>> UpdateSettingsAsync(
        Guid adminUserId,
        UpdatePlatformFinanceSettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.RestaurantCommissionRate is < 0m or > 0.50m)
            return HttpErrors.BadRequest<PlatformFinanceSummaryDto>(
                "INVALID_RESTAURANT_COMMISSION",
                "Tỷ lệ hoa hồng nhà hàng phải nằm trong khoảng 0% đến 50% (0.00 - 0.50).");

        if (request.ShipperCommissionRate is < 0m or > 0.50m)
            return HttpErrors.BadRequest<PlatformFinanceSummaryDto>(
                "INVALID_SHIPPER_COMMISSION",
                "Tỷ lệ chiết khấu phí ship phải nằm trong khoảng 0% đến 50% (0.00 - 0.50).");

        if (request.PlatformFeePerOrder is < 0m or > 100_000m)
            return HttpErrors.BadRequest<PlatformFinanceSummaryDto>(
                "INVALID_PLATFORM_FEE",
                "Phí nền tảng mỗi đơn phải nằm trong khoảng 0đ đến 100.000đ.");

        if (request.ShipperCodCreditLimit.HasValue && request.ShipperCodCreditLimit.Value is < 0m or > 50_000_000m)
            return HttpErrors.BadRequest<PlatformFinanceSummaryDto>(
                "INVALID_COD_CREDIT_LIMIT",
                "Hạn mức nợ COD của shipper phải nằm trong khoảng 0đ đến 50.000.000đ.");

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        treasury.RestaurantCommissionRate = Math.Round(request.RestaurantCommissionRate, 4);
        treasury.ShipperCommissionRate = Math.Round(request.ShipperCommissionRate, 4);
        treasury.PlatformFeePerOrder = Math.Round(request.PlatformFeePerOrder, 0, MidpointRounding.AwayFromZero);
        if (request.ShipperCodCreditLimit.HasValue)
        {
            treasury.ShipperCodCreditLimit = Math.Round(request.ShipperCodCreditLimit.Value, 0, MidpointRounding.AwayFromZero);
        }
        treasury.UpdatedAt = DateTime.UtcNow;
        treasury.UpdatedByAdminId = adminUserId;
        treasury.RowVersion++;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetSummaryAsync(cancellationToken);
    }

    public async Task<Result<PlatformTransactionDto>> WithdrawAsync(
        Guid adminUserId,
        PlatformWalletWithdrawRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Amount <= 0m)
            return HttpErrors.BadRequest<PlatformTransactionDto>("INVALID_WITHDRAW_AMOUNT", "Số tiền rút phải lớn hơn 0.");

        var description = request.Description?.Trim() ?? string.Empty;
        if (description.Length < 5 || description.Length > 400)
            return HttpErrors.BadRequest<PlatformTransactionDto>(
                "INVALID_WITHDRAW_DESCRIPTION",
                "Vui lòng nhập lý do/mã chứng từ rút quỹ (từ 5 đến 400 ký tự).");

        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);
        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);

        if (treasury.Balance < request.Amount)
            return HttpErrors.Conflict<PlatformTransactionDto>(
                "INSUFFICIENT_PLATFORM_BALANCE",
                $"Số dư Quỹ Nền tảng hiện tại ({treasury.Balance:N0}đ) không đủ để rút {request.Amount:N0}đ.");

        var now = DateTime.UtcNow;
        treasury.Balance -= request.Amount;
        treasury.TotalWithdrawn += request.Amount;
        treasury.UpdatedAt = now;
        treasury.UpdatedByAdminId = adminUserId;
        treasury.RowVersion++;

        var entry = new PlatformTransaction
        {
            PlatformWalletId = treasury.Id,
            Type = PlatformTransactionType.AdminWithdraw,
            Amount = -request.Amount,
            BalanceAfter = treasury.Balance,
            Description = description,
            PerformedByAdminId = adminUserId,
            CreatedAt = now
        };

        await _platformWalletRepository.AddTransactionAsync(entry, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        return Result<PlatformTransactionDto>.Success(new PlatformTransactionDto(
            Id: entry.Id,
            OrderId: null,
            OrderCode: null,
            Type: entry.Type.ToString(),
            Amount: entry.Amount,
            BalanceAfter: entry.BalanceAfter,
            Description: entry.Description,
            PerformedByAdminId: adminUserId,
            PerformedByAdminName: adminName,
            CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(entry.CreatedAt, DateTimeKind.Utc))));
    }

    public async Task<Result<BackfillSettlementsResponseDto>> BackfillCompletedOrdersAsync(
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        var unsettledIds = await _platformWalletRepository.GetUnsettledCompletedOrderIdsAsync(cancellationToken);
        var settledCount = 0;
        var skippedCount = 0;
        var addedNetRevenue = 0m;

        foreach (var orderId in unsettledIds)
        {
            var result = await _orderSettlementService.SettleOrderAsync(orderId, adminUserId, cancellationToken);
            if (result.IsSuccess && result.Data is not null)
            {
                settledCount++;
                addedNetRevenue += result.Data.PlatformNetRevenue;
            }
            else
            {
                skippedCount++;
            }
        }

        return Result<BackfillSettlementsResponseDto>.Success(new BackfillSettlementsResponseDto(
            SettledCount: settledCount,
            SkippedCount: skippedCount,
            AddedPlatformNetRevenue: addedNetRevenue));
    }

    public async Task<Result<List<ShipperCodDebtItemDto>>> GetShipperCodDebtsAsync(
        bool onlyDebtors = false,
        CancellationToken cancellationToken = default)
    {
        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var creditLimit = Math.Max(0m, treasury.ShipperCodCreditLimit);

        var shippers = await _context.Shippers
            .AsNoTracking()
            .Include(s => s.User)
            .Where(s => s.Status == ShipperStatus.Approved)
            .Select(s => new
            {
                s.Id,
                s.UserId,
                FullName = s.User.FullName,
                Phone = s.User.Phone,
                s.VehiclePlate,
                s.IsActive,
                s.IsAvailable,
                s.TotalDeliveredOrders,
                Balance = _context.Wallets
                    .Where(w => w.UserId == s.UserId)
                    .Select(w => (decimal?)w.Balance)
                    .FirstOrDefault() ?? 0m
            })
            .ToListAsync(cancellationToken);

        var items = shippers
            .Select(s =>
            {
                var currentDebt = s.Balance < 0m ? -s.Balance : 0m;
                var availableCapacity = Math.Max(0m, s.Balance + creditLimit);
                var isLocked = availableCapacity <= 0m;
                return new ShipperCodDebtItemDto(
                    ShipperId: s.Id,
                    UserId: s.UserId,
                    FullName: s.FullName,
                    Phone: s.Phone,
                    VehiclePlate: s.VehiclePlate,
                    IsActive: s.IsActive,
                    IsAvailable: s.IsAvailable,
                    TotalDeliveredOrders: s.TotalDeliveredOrders,
                    WalletBalance: s.Balance,
                    CurrentCodDebt: currentDebt,
                    CodCreditLimit: creditLimit,
                    AvailableCodCapacity: availableCapacity,
                    IsCodLocked: isLocked);
            })
            .Where(item => !onlyDebtors || item.CurrentCodDebt > 0m)
            .OrderByDescending(item => item.CurrentCodDebt)
            .ThenBy(item => item.WalletBalance)
            .ToList();

        return Result<List<ShipperCodDebtItemDto>>.Success(items);
    }

    public async Task<Result<ShipperCodDebtItemDto>> SettleShipperCodDebtAsync(
        Guid adminUserId,
        Guid shipperId,
        SettleShipperCodDebtRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_walletService is null)
            return HttpErrors.InternalServerError<ShipperCodDebtItemDto>("WALLET_SERVICE_UNAVAILABLE", "Dịch vụ ví không khả dụng.");

        if (request.Amount <= 0m)
            return HttpErrors.BadRequest<ShipperCodDebtItemDto>("INVALID_REPAYMENT_AMOUNT", "Số tiền nộp bù COD phải lớn hơn 0.");

        var description = request.Description?.Trim() ?? string.Empty;
        if (description.Length < 5 || description.Length > 400)
            return HttpErrors.BadRequest<ShipperCodDebtItemDto>(
                "INVALID_REPAYMENT_DESCRIPTION",
                "Vui lòng nhập nội dung / mã biên nhận thu tiền COD (từ 5 đến 400 ký tự).");

        var shipper = await _context.Shippers
            .AsNoTracking()
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.Id == shipperId, cancellationToken);

        if (shipper is null)
            return HttpErrors.NotFound<ShipperCodDebtItemDto>("SHIPPER_NOT_FOUND", "Không tìm thấy hồ sơ shipper.");

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        var note = $"[Admin {adminName ?? adminUserId.ToString()[..8]}] Nộp bù công nợ/ký quỹ COD: {description}";
        await _walletService.CreditAsync(
            shipper.UserId,
            request.Amount,
            WalletTransactionType.CodDebtRepayment,
            null,
            note,
            cancellationToken);

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var creditLimit = Math.Max(0m, treasury.ShipperCodCreditLimit);
        var updatedBalance = await _context.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == shipper.UserId)
            .Select(w => (decimal?)w.Balance)
            .FirstOrDefaultAsync(cancellationToken) ?? 0m;

        var currentDebt = updatedBalance < 0m ? -updatedBalance : 0m;
        var availableCapacity = Math.Max(0m, updatedBalance + creditLimit);

        return Result<ShipperCodDebtItemDto>.Success(new ShipperCodDebtItemDto(
            ShipperId: shipper.Id,
            UserId: shipper.UserId,
            FullName: shipper.User.FullName,
            Phone: shipper.User.Phone,
            VehiclePlate: shipper.VehiclePlate,
            IsActive: shipper.IsActive,
            IsAvailable: shipper.IsAvailable,
            TotalDeliveredOrders: shipper.TotalDeliveredOrders,
            WalletBalance: updatedBalance,
            CurrentCodDebt: currentDebt,
            CodCreditLimit: creditLimit,
            AvailableCodCapacity: availableCapacity,
            IsCodLocked: availableCapacity <= 0m));
    }
}
