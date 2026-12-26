using FoodDelivery.Common;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Finance;

public sealed class WalletTopUpService : IWalletTopUpService
{
    private const decimal MinTopUpAmount = 10_000m;
    private const decimal MaxTopUpAmount = 50_000_000m;

    private readonly FoodContext _context;
    private readonly IWalletService _walletService;
    private readonly IVnPayService _vnPayService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationService? _notificationService;

    public WalletTopUpService(
        FoodContext context,
        IWalletService walletService,
        IVnPayService vnPayService,
        IUnitOfWork unitOfWork,
        INotificationService? notificationService = null)
    {
        _context = context;
        _walletService = walletService;
        _vnPayService = vnPayService;
        _unitOfWork = unitOfWork;
        _notificationService = notificationService;
    }

    public async Task<Result<WalletTopUpDto>> CreateTopUpAsync(
        Guid userId,
        CreateWalletTopUpRequest request,
        HttpContext? httpContext,
        CancellationToken cancellationToken = default)
    {
        if (request.Amount < MinTopUpAmount || request.Amount > MaxTopUpAmount)
            return HttpErrors.BadRequest<WalletTopUpDto>(
                "INVALID_TOPUP_AMOUNT",
                $"Số tiền nạp phải từ {MinTopUpAmount:N0}đ đến {MaxTopUpAmount:N0}đ.");

        if (decimal.Truncate(request.Amount) != request.Amount)
            return HttpErrors.BadRequest<WalletTopUpDto>(
                "INVALID_TOPUP_AMOUNT",
                "Số tiền nạp phải là số nguyên VNĐ.");

        var method = ParseMethod(request.Method);
        var now = DateTime.UtcNow;
        var referenceCode = $"TOPUP-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var topUp = new WalletTopUp
        {
            Id = Guid.NewGuid(),
            ReferenceCode = referenceCode,
            UserId = userId,
            Amount = request.Amount,
            Method = method,
            Status = WalletTopUpStatus.Pending,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            CreatedAt = now
        };

        string? paymentUrl = null;
        if (method == WalletTopUpMethod.VnPay)
        {
            if (httpContext is null)
                return HttpErrors.InternalServerError<WalletTopUpDto>(
                    "VNPAY_CONTEXT_REQUIRED",
                    "Không thể khởi tạo phiên thanh toán VNPAY.");
            try
            {
                paymentUrl = _vnPayService.CreateTopUpPaymentUrl(topUp, httpContext);
            }
            catch (InvalidOperationException ex)
            {
                return HttpErrors.BadRequest<WalletTopUpDto>("VNPAY_CONFIG_ERROR", ex.Message);
            }
        }

        await _context.WalletTopUps.AddAsync(topUp, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var user = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.FullName, u.Phone })
            .FirstOrDefaultAsync(cancellationToken);

        return Result<WalletTopUpDto>.Success(MapToDto(topUp, paymentUrl, user?.FullName, user?.Phone, null));
    }

    public Task<bool> ExistsAsync(Guid topUpId, CancellationToken cancellationToken = default)
        => _context.WalletTopUps.AsNoTracking().AnyAsync(t => t.Id == topUpId, cancellationToken);

    public async Task<Result<WalletTopUpDto>> ProcessVnPayCallbackAsync(
        Guid topUpId,
        long paidAmountTimes100,
        string? gatewayTransactionNo,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);

        var topUp = await _context.WalletTopUps
            .Include(t => t.User)
            .Include(t => t.ReviewedByAdmin)
            .FirstOrDefaultAsync(t => t.Id == topUpId, cancellationToken);

        if (topUp is null)
            return HttpErrors.NotFound<WalletTopUpDto>("TOPUP_NOT_FOUND", "Không tìm thấy giao dịch nạp ví.");

        var expectedAmountTimes100 = (long)(topUp.Amount * 100m);
        if (paidAmountTimes100 != expectedAmountTimes100)
            return HttpErrors.BadRequest<WalletTopUpDto>("INVALID_PAYMENT_AMOUNT", "Số tiền thanh toán không khớp với lệnh nạp ví.");

        if (topUp.Status == WalletTopUpStatus.Completed)
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return Result<WalletTopUpDto>.Success(MapToDto(topUp, null));
        }

        if (topUp.Status != WalletTopUpStatus.Pending)
            return HttpErrors.Conflict<WalletTopUpDto>("TOPUP_ALREADY_CLOSED", "Giao dịch nạp ví đã kết thúc.");

        topUp.Status = WalletTopUpStatus.Completed;
        topUp.GatewayTransactionNo = string.IsNullOrWhiteSpace(gatewayTransactionNo) ? "VNPAY" : gatewayTransactionNo.Trim();
        topUp.CompletedAt = DateTime.UtcNow;

        await _walletService.CreditAsync(
            topUp.UserId,
            topUp.Amount,
            WalletTransactionType.TopUp,
            null,
            $"Nạp tiền vào ví qua VNPAY ({topUp.ReferenceCode}).",
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        await NotifyUserSafeAsync(
            topUp.UserId,
            "Nạp tiền vào ví thành công",
            $"Ví của bạn vừa được cộng +{topUp.Amount:N0}đ từ giao dịch {topUp.ReferenceCode}.");

        return Result<WalletTopUpDto>.Success(MapToDto(topUp, null));
    }

    public async Task<Result<PagedResponse<WalletTopUpDto>>> GetUserTopUpsAsync(
        Guid userId,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _context.WalletTopUps
            .AsNoTracking()
            .Include(t => t.User)
            .Include(t => t.ReviewedByAdmin)
            .Where(t => t.UserId == userId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Result<PagedResponse<WalletTopUpDto>>.Success(new PagedResponse<WalletTopUpDto>(
            Data: items.Select(t => MapToDto(t, null)).ToList(),
            Meta: new PaginationMeta(page, items.Count, total, (int)Math.Ceiling((double)total / pageSize))));
    }

    public async Task<Result<PagedResponse<WalletTopUpDto>>> GetAdminTopUpsAsync(
        WalletTopUpStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.WalletTopUps
            .AsNoTracking()
            .Include(t => t.User)
            .Include(t => t.ReviewedByAdmin)
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(t => t.Status == status.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Result<PagedResponse<WalletTopUpDto>>.Success(new PagedResponse<WalletTopUpDto>(
            Data: items.Select(t => MapToDto(t, null)).ToList(),
            Meta: new PaginationMeta(page, items.Count, total, (int)Math.Ceiling((double)total / pageSize))));
    }

    public async Task<Result<WalletTopUpDto>> ApproveTopUpByAdminAsync(
        Guid adminUserId,
        Guid topUpId,
        ApproveWalletTopUpRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);

        var topUp = await _context.WalletTopUps
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.Id == topUpId, cancellationToken);

        if (topUp is null)
            return HttpErrors.NotFound<WalletTopUpDto>("TOPUP_NOT_FOUND", "Không tìm thấy yêu cầu nạp ví.");

        if (topUp.Status == WalletTopUpStatus.Completed)
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return Result<WalletTopUpDto>.Success(MapToDto(topUp, null));
        }

        if (topUp.Status != WalletTopUpStatus.Pending)
            return HttpErrors.Conflict<WalletTopUpDto>("TOPUP_ALREADY_CLOSED", "Yêu cầu nạp ví không ở trạng thái chờ duyệt.");

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        topUp.Status = WalletTopUpStatus.Completed;
        topUp.ReviewedByAdminId = adminUserId;
        topUp.GatewayTransactionNo = string.IsNullOrWhiteSpace(request.GatewayTransactionNo)
            ? $"ADMIN-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : request.GatewayTransactionNo.Trim();
        if (!string.IsNullOrWhiteSpace(request.Note))
            topUp.Note = request.Note.Trim();
        topUp.CompletedAt = DateTime.UtcNow;

        await _walletService.CreditAsync(
            topUp.UserId,
            topUp.Amount,
            WalletTransactionType.TopUp,
            null,
            $"Nạp tiền vào ví ({topUp.ReferenceCode}) — Admin {adminName ?? "Hệ thống"} đã xác nhận.",
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        await NotifyUserSafeAsync(
            topUp.UserId,
            "Yêu cầu nạp ví đã được duyệt",
            $"Giao dịch nạp {topUp.Amount:N0}đ ({topUp.ReferenceCode}) đã được xác nhận và cộng vào ví của bạn.");

        return Result<WalletTopUpDto>.Success(MapToDto(topUp, null, reviewedByAdminName: adminName));
    }

    public async Task<Result<WalletTopUpDto>> RejectTopUpByAdminAsync(
        Guid adminUserId,
        Guid topUpId,
        RejectWalletTopUpRequest request,
        CancellationToken cancellationToken = default)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 5 || reason.Length > 300)
            return HttpErrors.BadRequest<WalletTopUpDto>("INVALID_REASON", "Vui lòng nhập lý do từ chối (5–300 ký tự).");

        var topUp = await _context.WalletTopUps
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.Id == topUpId, cancellationToken);

        if (topUp is null)
            return HttpErrors.NotFound<WalletTopUpDto>("TOPUP_NOT_FOUND", "Không tìm thấy yêu cầu nạp ví.");

        if (topUp.Status != WalletTopUpStatus.Pending)
            return HttpErrors.Conflict<WalletTopUpDto>("TOPUP_ALREADY_CLOSED", "Yêu cầu nạp ví đã được xử lý trước đó.");

        topUp.Status = WalletTopUpStatus.Cancelled;
        topUp.ReviewedByAdminId = adminUserId;
        topUp.Note = reason;
        topUp.CompletedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        await NotifyUserSafeAsync(
            topUp.UserId,
            "Yêu cầu nạp ví bị từ chối",
            $"Giao dịch {topUp.ReferenceCode} ({topUp.Amount:N0}đ) bị từ chối. Lý do: {reason}");

        return Result<WalletTopUpDto>.Success(MapToDto(topUp, null, reviewedByAdminName: adminName));
    }

    private static WalletTopUpMethod ParseMethod(string? raw)
        => string.Equals(raw?.Trim(), "BankTransfer", StringComparison.OrdinalIgnoreCase)
            ? WalletTopUpMethod.BankTransfer
            : WalletTopUpMethod.VnPay;

    private async Task NotifyUserSafeAsync(Guid userId, string title, string message)
    {
        if (_notificationService is null) return;
        try
        {
            await _notificationService.CreateNotificationAsync(userId, new NotificationRequest
            {
                Title = title,
                Message = message,
                Type = (int)NotificationType.SYSTEM,
                Link = "/account?tab=wallet"
            });
        }
        catch
        {
            // Không làm gián đoạn luồng tài chính khi gửi thông báo lỗi
        }
    }

    private static WalletTopUpDto MapToDto(
        WalletTopUp topUp,
        string? paymentUrl,
        string? userFullName = null,
        string? userPhone = null,
        string? reviewedByAdminName = null) => new(
        Id: topUp.Id,
        ReferenceCode: topUp.ReferenceCode,
        UserId: topUp.UserId,
        UserFullName: userFullName ?? topUp.User?.FullName ?? string.Empty,
        UserPhone: userPhone ?? topUp.User?.Phone ?? string.Empty,
        Amount: topUp.Amount,
        Method: topUp.Method.ToString(),
        Status: topUp.Status.ToString(),
        Note: topUp.Note,
        GatewayTransactionNo: topUp.GatewayTransactionNo,
        PaymentUrl: paymentUrl,
        ReviewedByAdminName: reviewedByAdminName ?? topUp.ReviewedByAdmin?.FullName,
        CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(topUp.CreatedAt, DateTimeKind.Utc)),
        CompletedAt: topUp.CompletedAt.HasValue
            ? new DateTimeOffset(DateTime.SpecifyKind(topUp.CompletedAt.Value, DateTimeKind.Utc))
            : null);
}
