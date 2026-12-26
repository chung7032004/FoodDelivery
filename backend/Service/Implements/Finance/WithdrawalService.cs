using FoodDelivery.Common;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Finance;

public sealed class WithdrawalService : IWithdrawalService
{
    private const decimal MinWithdrawalAmount = 20_000m;
    private const decimal MaxWithdrawalAmount = 100_000_000m;

    private readonly FoodContext _context;
    private readonly IWalletService _walletService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationService? _notificationService;

    public WithdrawalService(
        FoodContext context,
        IWalletService walletService,
        IUnitOfWork unitOfWork,
        INotificationService? notificationService = null)
    {
        _context = context;
        _walletService = walletService;
        _unitOfWork = unitOfWork;
        _notificationService = notificationService;
    }

    public async Task<Result<WithdrawalRequestDto>> CreateWithdrawalAsync(
        Guid userId,
        CreateWithdrawalRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (request.Amount < MinWithdrawalAmount || request.Amount > MaxWithdrawalAmount)
            return HttpErrors.BadRequest<WithdrawalRequestDto>(
                "INVALID_WITHDRAWAL_AMOUNT",
                $"Số tiền rút phải từ {MinWithdrawalAmount:N0}đ đến {MaxWithdrawalAmount:N0}đ.");

        if (decimal.Truncate(request.Amount) != request.Amount)
            return HttpErrors.BadRequest<WithdrawalRequestDto>(
                "INVALID_WITHDRAWAL_AMOUNT",
                "Số tiền rút phải là số nguyên VNĐ.");

        var bankName = request.BankName?.Trim() ?? string.Empty;
        var accountNumber = request.BankAccountNumber?.Trim() ?? string.Empty;
        var accountHolder = request.BankAccountHolder?.Trim() ?? string.Empty;

        if (bankName.Length < 2 || bankName.Length > 120)
            return HttpErrors.BadRequest<WithdrawalRequestDto>("INVALID_BANK_NAME", "Vui lòng nhập tên ngân hàng hợp lệ.");
        if (accountNumber.Length < 6 || accountNumber.Length > 40)
            return HttpErrors.BadRequest<WithdrawalRequestDto>("INVALID_BANK_ACCOUNT", "Vui lòng nhập số tài khoản hợp lệ.");
        if (accountHolder.Length < 2 || accountHolder.Length > 120)
            return HttpErrors.BadRequest<WithdrawalRequestDto>("INVALID_ACCOUNT_HOLDER", "Vui lòng nhập tên chủ tài khoản.");

        var now = DateTime.UtcNow;
        var requestCode = $"WD-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);
        try
        {
            // Khấu trừ tạm giữ ngay trong cùng transaction để chống rút trùng số dư
            await _walletService.DebitAsync(
                userId,
                request.Amount,
                WalletTransactionType.Withdraw,
                null,
                $"Tạm giữ tiền yêu cầu rút về ngân hàng {bankName} ({requestCode}).",
                cancellationToken);

            var withdrawal = new WithdrawalRequest
            {
                Id = Guid.NewGuid(),
                RequestCode = requestCode,
                UserId = userId,
                Amount = request.Amount,
                BankName = bankName,
                BankAccountNumber = accountNumber,
                BankAccountHolder = accountHolder,
                Status = WithdrawalRequestStatus.Pending,
                UserNote = string.IsNullOrWhiteSpace(request.UserNote) ? null : request.UserNote.Trim(),
                CreatedAt = now
            };

            await _context.WithdrawalRequests.AddAsync(withdrawal, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            var user = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.FullName, u.Phone })
                .FirstOrDefaultAsync(cancellationToken);
            return Result<WithdrawalRequestDto>.Success(MapToDto(withdrawal, user?.FullName, user?.Phone, null));
        }
        catch (AppException ex)
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            return Result<WithdrawalRequestDto>.Failure(ex.ErrorCode, ex.Message, ex.StatusCode);
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<Result<PagedResponse<WithdrawalRequestDto>>> GetUserWithdrawalsAsync(
        Guid userId,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _context.WithdrawalRequests
            .AsNoTracking()
            .Include(w => w.User)
            .Include(w => w.ReviewedByAdmin)
            .Where(w => w.UserId == userId);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(w => w.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Result<PagedResponse<WithdrawalRequestDto>>.Success(new PagedResponse<WithdrawalRequestDto>(
            Data: items.Select(w => MapToDto(w)).ToList(),
            Meta: new PaginationMeta(page, items.Count, total, (int)Math.Ceiling((double)total / pageSize))));
    }

    public async Task<Result<PagedResponse<WithdrawalRequestDto>>> GetAdminWithdrawalsAsync(
        WithdrawalRequestStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.WithdrawalRequests
            .AsNoTracking()
            .Include(w => w.User)
            .Include(w => w.ReviewedByAdmin)
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(w => w.Status == status.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(w => w.Status == WithdrawalRequestStatus.Pending)
            .ThenByDescending(w => w.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Result<PagedResponse<WithdrawalRequestDto>>.Success(new PagedResponse<WithdrawalRequestDto>(
            Data: items.Select(w => MapToDto(w)).ToList(),
            Meta: new PaginationMeta(page, items.Count, total, (int)Math.Ceiling((double)total / pageSize))));
    }

    public async Task<Result<WithdrawalRequestDto>> ApproveWithdrawalAsync(
        Guid adminUserId,
        Guid withdrawalId,
        ApproveWithdrawalRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var transferRef = request.BankTransferReference?.Trim() ?? string.Empty;
        if (transferRef.Length < 3 || transferRef.Length > 120)
            return HttpErrors.BadRequest<WithdrawalRequestDto>(
                "INVALID_TRANSFER_REF",
                "Vui lòng nhập mã giao dịch chuyển khoản (UNC / Mã tham chiếu ngân hàng).");

        var withdrawal = await _context.WithdrawalRequests
            .Include(w => w.User)
            .FirstOrDefaultAsync(w => w.Id == withdrawalId, cancellationToken);

        if (withdrawal is null)
            return HttpErrors.NotFound<WithdrawalRequestDto>("WITHDRAWAL_NOT_FOUND", "Không tìm thấy yêu cầu rút tiền.");

        if (withdrawal.Status != WithdrawalRequestStatus.Pending)
            return HttpErrors.Conflict<WithdrawalRequestDto>("WITHDRAWAL_ALREADY_REVIEWED", "Yêu cầu rút tiền đã được xử lý trước đó.");

        withdrawal.Status = WithdrawalRequestStatus.Approved;
        withdrawal.BankTransferReference = transferRef;
        withdrawal.AdminNote = string.IsNullOrWhiteSpace(request.AdminNote) ? null : request.AdminNote.Trim();
        withdrawal.ReviewedByAdminId = adminUserId;
        withdrawal.ReviewedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        await NotifyUserSafeAsync(
            withdrawal.UserId,
            "Yêu cầu rút tiền đã được duyệt",
            $"Lệnh rút {withdrawal.Amount:N0}đ ({withdrawal.RequestCode}) đã được chuyển khoản về {withdrawal.BankName} - {withdrawal.BankAccountNumber}. Mã giao dịch: {transferRef}.");

        return Result<WithdrawalRequestDto>.Success(MapToDto(withdrawal, reviewedByAdminName: adminName));
    }

    public async Task<Result<WithdrawalRequestDto>> RejectWithdrawalAsync(
        Guid adminUserId,
        Guid withdrawalId,
        RejectWithdrawalRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var reason = request.AdminNote?.Trim() ?? string.Empty;
        if (reason.Length < 5 || reason.Length > 400)
            return HttpErrors.BadRequest<WithdrawalRequestDto>(
                "INVALID_REJECT_REASON",
                "Vui lòng nhập lý do từ chối (5–400 ký tự).");

        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);

        var withdrawal = await _context.WithdrawalRequests
            .Include(w => w.User)
            .FirstOrDefaultAsync(w => w.Id == withdrawalId, cancellationToken);

        if (withdrawal is null)
            return HttpErrors.NotFound<WithdrawalRequestDto>("WITHDRAWAL_NOT_FOUND", "Không tìm thấy yêu cầu rút tiền.");

        if (withdrawal.Status != WithdrawalRequestStatus.Pending)
            return HttpErrors.Conflict<WithdrawalRequestDto>("WITHDRAWAL_ALREADY_REVIEWED", "Yêu cầu rút tiền đã được xử lý trước đó.");

        withdrawal.Status = WithdrawalRequestStatus.Rejected;
        withdrawal.AdminNote = reason;
        withdrawal.ReviewedByAdminId = adminUserId;
        withdrawal.ReviewedAt = DateTime.UtcNow;

        // Hoàn lại toàn bộ số tiền đã tạm giữ về ví người dùng
        await _walletService.CreditAsync(
            withdrawal.UserId,
            withdrawal.Amount,
            WalletTransactionType.WithdrawalRefund,
            null,
            $"Hoàn tiền yêu cầu rút {withdrawal.RequestCode} bị từ chối: {reason}",
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        var adminName = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == adminUserId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken);

        await NotifyUserSafeAsync(
            withdrawal.UserId,
            "Yêu cầu rút tiền bị từ chối & đã hoàn ví",
            $"Lệnh rút {withdrawal.Amount:N0}đ ({withdrawal.RequestCode}) bị từ chối ({reason}). Số tiền đã được hoàn lại vào ví của bạn.");

        return Result<WithdrawalRequestDto>.Success(MapToDto(withdrawal, reviewedByAdminName: adminName));
    }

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
            // Ignore notification failures in financial flow
        }
    }

    private static WithdrawalRequestDto MapToDto(
        WithdrawalRequest w,
        string? userFullName = null,
        string? userPhone = null,
        string? reviewedByAdminName = null) => new(
        Id: w.Id,
        RequestCode: w.RequestCode,
        UserId: w.UserId,
        UserFullName: userFullName ?? w.User?.FullName ?? string.Empty,
        UserPhone: userPhone ?? w.User?.Phone ?? string.Empty,
        Amount: w.Amount,
        BankName: w.BankName,
        BankAccountNumber: w.BankAccountNumber,
        BankAccountHolder: w.BankAccountHolder,
        Status: w.Status.ToString(),
        UserNote: w.UserNote,
        AdminNote: w.AdminNote,
        BankTransferReference: w.BankTransferReference,
        ReviewedByAdminName: reviewedByAdminName ?? w.ReviewedByAdmin?.FullName,
        CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(w.CreatedAt, DateTimeKind.Utc)),
        ReviewedAt: w.ReviewedAt.HasValue
            ? new DateTimeOffset(DateTime.SpecifyKind(w.ReviewedAt.Value, DateTimeKind.Utc))
            : null);
}
