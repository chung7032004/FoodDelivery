using System.Text.RegularExpressions;
using FoodDelivery.Common;
using FoodDelivery.DTOs.Voucher;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IVoucher;

namespace FoodDelivery.Service.Implements;

public sealed class VoucherService : IVoucherService
{
    private static readonly Regex CodePattern = new(@"^[A-Z0-9_-]{3,50}$", RegexOptions.Compiled);

    private readonly IVoucherRepository _voucherRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IVoucherDiscountResolver _discountResolver;
    private readonly IUnitOfWork _unitOfWork;

    public VoucherService(
        IVoucherRepository voucherRepository,
        IRestaurantRepository restaurantRepository,
        IVoucherDiscountResolver discountResolver,
        IUnitOfWork unitOfWork)
    {
        _voucherRepository = voucherRepository;
        _restaurantRepository = restaurantRepository;
        _discountResolver = discountResolver;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<PagedResponse<VoucherResponseDto>>> GetAdminVouchersAsync(
        string? search,
        VoucherScope? scope,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await _voucherRepository.GetPagedForAdminAsync(
            search, scope, discountType, isActive, page, pageSize, cancellationToken);

        var now = DateTime.UtcNow;
        var data = items.Select(v => MapToDto(v, now)).ToList();
        return Result<PagedResponse<VoucherResponseDto>>.Success(new PagedResponse<VoucherResponseDto>(
            Data: data,
            Meta: new PaginationMeta(
                Page: page,
                PageSize: pageSize,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize))));
    }

    public async Task<Result<VoucherResponseDto>> CreatePlatformVoucherAsync(
        Guid adminUserId,
        CreateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        return await CreateVoucherInternalAsync(
            creatorUserId: adminUserId,
            scope: VoucherScope.Platform,
            restaurantId: null,
            request: request,
            cancellationToken: cancellationToken);
    }

    public async Task<Result<VoucherResponseDto>> UpdateAdminVoucherAsync(
        Guid voucherId,
        UpdateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null)
            return HttpErrors.NotFound<VoucherResponseDto>("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi.");

        return await UpdateVoucherInternalAsync(voucher, request, allowFirstOrderOnly: true, cancellationToken);
    }

    public async Task<Result> ToggleAdminVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default)
    {
        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null)
            return HttpErrors.NotFound("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi.");

        voucher.IsActive = !voucher.IsActive;
        voucher.UpdatedAt = DateTime.UtcNow;
        await _voucherRepository.UpdateAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> DeleteAdminVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default)
    {
        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null)
            return HttpErrors.NotFound("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi.");

        if (voucher.UsedCount > 0)
            return HttpErrors.BadRequest(
                "VOUCHER_IN_USE",
                "Mã khuyến mãi đã có lượt sử dụng, không thể xóa vĩnh viễn. Hãy tạm dừng thay vì xóa.");

        await _voucherRepository.DeleteAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<PagedResponse<VoucherResponseDto>>> GetRestaurantVouchersAsync(
        Guid userId,
        string? search,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var restaurant = await GetApprovedRestaurantForUserAsync(userId);
        if (restaurant is null)
            return HttpErrors.NotFound<PagedResponse<VoucherResponseDto>>(
                "RESTAURANT_NOT_FOUND",
                "Không tìm thấy nhà hàng đã duyệt gắn với tài khoản này.");

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var (items, totalCount) = await _voucherRepository.GetPagedForRestaurantAsync(
            restaurant.Id, search, discountType, isActive, page, pageSize, cancellationToken);

        var now = DateTime.UtcNow;
        var data = items.Select(v => MapToDto(v, now)).ToList();
        return Result<PagedResponse<VoucherResponseDto>>.Success(new PagedResponse<VoucherResponseDto>(
            Data: data,
            Meta: new PaginationMeta(
                Page: page,
                PageSize: pageSize,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize))));
    }

    public async Task<Result<VoucherResponseDto>> CreateRestaurantVoucherAsync(
        Guid ownerUserId,
        CreateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var restaurant = await GetApprovedRestaurantForUserAsync(ownerUserId);
        if (restaurant is null)
            return HttpErrors.NotFound<VoucherResponseDto>(
                "RESTAURANT_NOT_FOUND",
                "Không tìm thấy nhà hàng đã duyệt gắn với tài khoản này.");

        if (request.DiscountType == VoucherDiscountType.FreeShip)
            return HttpErrors.BadRequest<VoucherResponseDto>(
                "FREESHIP_PLATFORM_ONLY",
                "Mã miễn phí giao hàng chỉ do quản trị viên hệ thống phát hành.");

        request.FirstOrderOnly = false;
        return await CreateVoucherInternalAsync(
            creatorUserId: ownerUserId,
            scope: VoucherScope.Restaurant,
            restaurantId: restaurant.Id,
            request: request,
            cancellationToken: cancellationToken);
    }

    public async Task<Result<VoucherResponseDto>> UpdateRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        UpdateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var restaurant = await GetApprovedRestaurantForUserAsync(ownerUserId);
        if (restaurant is null)
            return HttpErrors.NotFound<VoucherResponseDto>(
                "RESTAURANT_NOT_FOUND",
                "Không tìm thấy nhà hàng đã duyệt gắn với tài khoản này.");

        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null || voucher.Scope != VoucherScope.Restaurant || voucher.RestaurantId != restaurant.Id)
            return HttpErrors.NotFound<VoucherResponseDto>("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi của nhà hàng.");

        if (request.DiscountType == VoucherDiscountType.FreeShip)
            return HttpErrors.BadRequest<VoucherResponseDto>(
                "FREESHIP_PLATFORM_ONLY",
                "Mã miễn phí giao hàng chỉ do quản trị viên hệ thống phát hành.");

        return await UpdateVoucherInternalAsync(voucher, request, allowFirstOrderOnly: false, cancellationToken);
    }

    public async Task<Result> ToggleRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var restaurant = await GetApprovedRestaurantForUserAsync(ownerUserId);
        if (restaurant is null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Không tìm thấy nhà hàng đã duyệt gắn với tài khoản này.");

        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null || voucher.Scope != VoucherScope.Restaurant || voucher.RestaurantId != restaurant.Id)
            return HttpErrors.NotFound("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi của nhà hàng.");

        voucher.IsActive = !voucher.IsActive;
        voucher.UpdatedAt = DateTime.UtcNow;
        await _voucherRepository.UpdateAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> DeleteRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var restaurant = await GetApprovedRestaurantForUserAsync(ownerUserId);
        if (restaurant is null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Không tìm thấy nhà hàng đã duyệt gắn với tài khoản này.");

        var voucher = await _voucherRepository.GetByIdAsync(voucherId, cancellationToken);
        if (voucher is null || voucher.Scope != VoucherScope.Restaurant || voucher.RestaurantId != restaurant.Id)
            return HttpErrors.NotFound("VOUCHER_NOT_FOUND", "Không tìm thấy mã khuyến mãi của nhà hàng.");

        if (voucher.UsedCount > 0)
            return HttpErrors.BadRequest(
                "VOUCHER_IN_USE",
                "Mã khuyến mãi đã có lượt sử dụng, không thể xóa vĩnh viễn. Hãy tạm dừng thay vì xóa.");

        await _voucherRepository.DeleteAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<List<VoucherResponseDto>>> GetPublicPromotionsAsync(
        Guid? restaurantId = null,
        VoucherDiscountType? discountType = null,
        CancellationToken cancellationToken = default)
    {
        var vouchers = await _voucherRepository.GetPublicActiveAsync(restaurantId, discountType, cancellationToken);
        var now = DateTime.UtcNow;
        return Result<List<VoucherResponseDto>>.Success(vouchers.Select(v => MapToDto(v, now)).ToList());
    }

    public async Task<Result<List<AvailableVoucherDto>>> GetAvailableForCheckoutAsync(
        Guid userId,
        Guid restaurantId,
        decimal subtotal,
        decimal shippingFee,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var candidates = await _voucherRepository.GetCandidateForCheckoutAsync(restaurantId, now, cancellationToken);
        var userUsages = await _voucherRepository.GetUserAppliedUsageCountsAsync(
            userId, candidates.Select(v => v.Id), cancellationToken);
        var hasExistingOrder = candidates.Any(v => v.FirstOrderOnly)
            && await _voucherRepository.HasUserCompletedOrderAsync(userId, cancellationToken);

        var result = new List<AvailableVoucherDto>(candidates.Count);
        foreach (var voucher in candidates)
        {
            var userUsedCount = userUsages.GetValueOrDefault(voucher.Id, 0);
            var validationError = EvaluateEligibility(
                voucher, restaurantId, subtotal, now, userUsedCount, hasExistingOrder);

            var strategy = _discountResolver.Resolve(voucher.DiscountType);
            var breakdown = validationError is null
                ? strategy.Calculate(voucher, subtotal, shippingFee)
                : new VoucherDiscountBreakdown(0m, 0m);

            var baseDto = MapToDto(voucher, now);
            result.Add(new AvailableVoucherDto
            {
                Id = baseDto.Id,
                Code = baseDto.Code,
                Title = baseDto.Title,
                Description = baseDto.Description,
                Scope = baseDto.Scope,
                RestaurantId = baseDto.RestaurantId,
                RestaurantName = baseDto.RestaurantName,
                DiscountType = baseDto.DiscountType,
                DiscountValue = baseDto.DiscountValue,
                MaxDiscountAmount = baseDto.MaxDiscountAmount,
                MinOrderAmount = baseDto.MinOrderAmount,
                FirstOrderOnly = baseDto.FirstOrderOnly,
                StartAt = baseDto.StartAt,
                EndAt = baseDto.EndAt,
                UsageLimit = baseDto.UsageLimit,
                UsedCount = baseDto.UsedCount,
                UsageLimitPerUser = baseDto.UsageLimitPerUser,
                IsActive = baseDto.IsActive,
                Status = baseDto.Status,
                CreatedAt = baseDto.CreatedAt,
                IsEligible = validationError is null && breakdown.TotalDiscount > 0,
                IneligibleReason = validationError?.Message ?? (breakdown.TotalDiscount <= 0 ? "Không áp dụng giảm giá cho đơn này." : null),
                EstimatedFoodDiscount = breakdown.FoodDiscount,
                EstimatedShippingDiscount = breakdown.ShippingDiscount,
                EstimatedTotalDiscount = breakdown.TotalDiscount,
                UserUsedCount = userUsedCount
            });
        }

        var ordered = result
            .OrderByDescending(v => v.IsEligible)
            .ThenByDescending(v => v.EstimatedTotalDiscount)
            .ThenBy(v => v.MinOrderAmount)
            .ToList();

        return Result<List<AvailableVoucherDto>>.Success(ordered);
    }

    public async Task<Result<VoucherPreviewResponseDto>> PreviewAsync(
        Guid userId,
        VoucherPreviewRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = NormalizeCode(request.Code);
        if (string.IsNullOrEmpty(normalizedCode))
            return HttpErrors.BadRequest<VoucherPreviewResponseDto>("VOUCHER_CODE_REQUIRED", "Vui lòng nhập mã khuyến mãi.");

        var voucher = await _voucherRepository.GetByCodeAsync(normalizedCode, cancellationToken);
        if (voucher is null)
            return HttpErrors.NotFound<VoucherPreviewResponseDto>("VOUCHER_NOT_FOUND", "Mã khuyến mãi không tồn tại.");

        var now = DateTime.UtcNow;
        var userUsedCount = await _voucherRepository.CountUserAppliedUsagesAsync(voucher.Id, userId, cancellationToken);
        var hasExistingOrder = voucher.FirstOrderOnly
            && await _voucherRepository.HasUserCompletedOrderAsync(userId, cancellationToken);

        var validationError = EvaluateEligibility(
            voucher, request.RestaurantId, request.Subtotal, now, userUsedCount, hasExistingOrder);
        if (validationError is not null)
            return HttpErrors.BadRequest<VoucherPreviewResponseDto>(validationError.Value.ErrorCode, validationError.Value.Message);

        var strategy = _discountResolver.Resolve(voucher.DiscountType);
        var breakdown = strategy.Calculate(voucher, request.Subtotal, request.ShippingFee);
        if (breakdown.TotalDiscount <= 0)
            return HttpErrors.BadRequest<VoucherPreviewResponseDto>(
                "VOUCHER_NO_DISCOUNT",
                "Mã khuyến mãi không tạo ra mức giảm cho đơn hàng này.");

        var finalTotal = Math.Max(
            0m,
            (request.Subtotal - breakdown.FoodDiscount) + (request.ShippingFee - breakdown.ShippingDiscount));

        return Result<VoucherPreviewResponseDto>.Success(new VoucherPreviewResponseDto
        {
            VoucherId = voucher.Id,
            Code = voucher.Code,
            Title = voucher.Title,
            Scope = voucher.Scope,
            DiscountType = voucher.DiscountType,
            FoodDiscountAmount = breakdown.FoodDiscount,
            ShippingDiscountAmount = breakdown.ShippingDiscount,
            TotalDiscountAmount = breakdown.TotalDiscount,
            FinalTotalAmount = finalTotal
        });
    }

    public async Task<Result<AppliedVoucherResult>> ReserveAndApplyForOrderAsync(
        Guid userId,
        Guid orderId,
        string voucherCode,
        Guid restaurantId,
        decimal subtotal,
        decimal shippingFee,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = NormalizeCode(voucherCode);
        if (string.IsNullOrEmpty(normalizedCode))
            return HttpErrors.BadRequest<AppliedVoucherResult>("VOUCHER_CODE_REQUIRED", "Mã khuyến mãi không hợp lệ.");

        var voucher = await _voucherRepository.GetByCodeAsync(normalizedCode, cancellationToken);
        if (voucher is null)
            return HttpErrors.NotFound<AppliedVoucherResult>("VOUCHER_NOT_FOUND", "Mã khuyến mãi không tồn tại.");

        var now = DateTime.UtcNow;
        var userUsedCount = await _voucherRepository.CountUserAppliedUsagesAsync(voucher.Id, userId, cancellationToken);
        var hasExistingOrder = voucher.FirstOrderOnly
            && await _voucherRepository.HasUserCompletedOrderAsync(userId, cancellationToken);

        var validationError = EvaluateEligibility(
            voucher, restaurantId, subtotal, now, userUsedCount, hasExistingOrder);
        if (validationError is not null)
            return HttpErrors.BadRequest<AppliedVoucherResult>(validationError.Value.ErrorCode, validationError.Value.Message);

        var strategy = _discountResolver.Resolve(voucher.DiscountType);
        var breakdown = strategy.Calculate(voucher, subtotal, shippingFee);
        if (breakdown.TotalDiscount <= 0)
            return HttpErrors.BadRequest<AppliedVoucherResult>(
                "VOUCHER_NO_DISCOUNT",
                "Mã khuyến mãi không áp dụng mức giảm cho đơn hàng này.");

        // Atomic conditional increment to prevent race conditions under concurrent checkouts.
        var incremented = await _voucherRepository.TryIncrementUsedCountAsync(voucher.Id, cancellationToken);
        if (incremented == 0)
            return HttpErrors.Conflict<AppliedVoucherResult>(
                "VOUCHER_USAGE_LIMIT_REACHED",
                "Mã khuyến mãi vừa hết lượt sử dụng.");

        await _voucherRepository.AddUsageAsync(new VoucherUsage
        {
            VoucherId = voucher.Id,
            UserId = userId,
            OrderId = orderId,
            FoodDiscountAmount = breakdown.FoodDiscount,
            ShippingDiscountAmount = breakdown.ShippingDiscount,
            Status = VoucherUsageStatus.Applied,
            UsedAt = now
        }, cancellationToken);

        return Result<AppliedVoucherResult>.Success(new AppliedVoucherResult(
            voucher.Id,
            voucher.Code,
            breakdown.FoodDiscount,
            breakdown.ShippingDiscount));
    }

    public async Task RecalculateForOrderAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (!order.VoucherId.HasValue)
        {
            order.FoodDiscountAmount = 0m;
            order.ShippingDiscountAmount = 0m;
            return;
        }

        var usage = await _voucherRepository.GetAppliedUsageByOrderIdAsync(order.Id, cancellationToken);
        var voucher = usage?.Voucher ?? await _voucherRepository.GetByIdAsync(order.VoucherId.Value, cancellationToken);

        if (voucher is null || order.Subtotal < voucher.MinOrderAmount)
        {
            // Order no longer meets voucher minimum amount after out-of-stock removal -> release voucher cleanly.
            await ReleaseForOrderAsync(order.Id, cancellationToken);
            order.VoucherId = null;
            order.VoucherCode = null;
            order.FoodDiscountAmount = 0m;
            order.ShippingDiscountAmount = 0m;
            return;
        }

        var strategy = _discountResolver.Resolve(voucher.DiscountType);
        var breakdown = strategy.Calculate(voucher, order.Subtotal, order.ShippingFee);
        order.FoodDiscountAmount = breakdown.FoodDiscount;
        order.ShippingDiscountAmount = breakdown.ShippingDiscount;

        if (usage is not null)
        {
            usage.FoodDiscountAmount = breakdown.FoodDiscount;
            usage.ShippingDiscountAmount = breakdown.ShippingDiscount;
        }
    }

    public async Task ReleaseForOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var usage = await _voucherRepository.GetAppliedUsageByOrderIdAsync(orderId, cancellationToken);
        if (usage is null)
            return;

        usage.Status = VoucherUsageStatus.Released;
        usage.ReleasedAt = DateTime.UtcNow;
        await _voucherRepository.DecrementUsedCountAsync(usage.VoucherId, cancellationToken);
    }

    private async Task<Result<VoucherResponseDto>> CreateVoucherInternalAsync(
        Guid creatorUserId,
        VoucherScope scope,
        Guid? restaurantId,
        CreateVoucherDto request,
        CancellationToken cancellationToken)
    {
        var normalizedCode = NormalizeCode(request.Code);
        if (!CodePattern.IsMatch(normalizedCode))
            return HttpErrors.BadRequest<VoucherResponseDto>(
                "INVALID_VOUCHER_CODE",
                "Mã khuyến mãi phải dài 3–50 ký tự, chỉ gồm chữ cái, số, dấu gạch ngang hoặc gạch dưới.");

        var validationError = ValidateVoucherFields(
            request.Title,
            request.DiscountType,
            request.DiscountValue,
            request.MaxDiscountAmount,
            request.MinOrderAmount,
            request.StartAt,
            request.EndAt,
            request.UsageLimit,
            request.UsageLimitPerUser);
        if (validationError is not null)
            return HttpErrors.BadRequest<VoucherResponseDto>(validationError.Value.ErrorCode, validationError.Value.Message);

        if (await _voucherRepository.CodeExistsAsync(normalizedCode, null, cancellationToken))
            return HttpErrors.Conflict<VoucherResponseDto>("VOUCHER_CODE_EXISTS", $"Mã khuyến mãi '{normalizedCode}' đã tồn tại.");

        var voucher = new Entities.Voucher
        {
            Code = normalizedCode,
            Title = request.Title.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Scope = scope,
            RestaurantId = restaurantId,
            DiscountType = request.DiscountType,
            DiscountValue = request.DiscountValue,
            MaxDiscountAmount = request.MaxDiscountAmount,
            MinOrderAmount = request.MinOrderAmount,
            FirstOrderOnly = scope == VoucherScope.Platform && request.FirstOrderOnly,
            StartAt = ToUtc(request.StartAt),
            EndAt = ToUtc(request.EndAt),
            UsageLimit = request.UsageLimit,
            UsageLimitPerUser = request.UsageLimitPerUser,
            IsActive = request.IsActive,
            CreatedByUserId = creatorUserId,
            CreatedAt = DateTime.UtcNow
        };

        await _voucherRepository.AddAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var created = await _voucherRepository.GetByIdAsync(voucher.Id, cancellationToken) ?? voucher;
        return Result<VoucherResponseDto>.Success(MapToDto(created, DateTime.UtcNow));
    }

    private async Task<Result<VoucherResponseDto>> UpdateVoucherInternalAsync(
        Entities.Voucher voucher,
        UpdateVoucherDto request,
        bool allowFirstOrderOnly,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateVoucherFields(
            request.Title,
            request.DiscountType,
            request.DiscountValue,
            request.MaxDiscountAmount,
            request.MinOrderAmount,
            request.StartAt,
            request.EndAt,
            request.UsageLimit,
            request.UsageLimitPerUser);
        if (validationError is not null)
            return HttpErrors.BadRequest<VoucherResponseDto>(validationError.Value.ErrorCode, validationError.Value.Message);

        if (request.UsageLimit.HasValue && request.UsageLimit.Value < voucher.UsedCount)
            return HttpErrors.BadRequest<VoucherResponseDto>(
                "INVALID_USAGE_LIMIT",
                $"Tổng lượt sử dụng ({request.UsageLimit.Value}) không thể nhỏ hơn số lượt đã dùng ({voucher.UsedCount}).");

        voucher.Title = request.Title.Trim();
        voucher.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        voucher.DiscountType = request.DiscountType;
        voucher.DiscountValue = request.DiscountValue;
        voucher.MaxDiscountAmount = request.MaxDiscountAmount;
        voucher.MinOrderAmount = request.MinOrderAmount;
        voucher.FirstOrderOnly = allowFirstOrderOnly && voucher.Scope == VoucherScope.Platform && request.FirstOrderOnly;
        voucher.StartAt = ToUtc(request.StartAt);
        voucher.EndAt = ToUtc(request.EndAt);
        voucher.UsageLimit = request.UsageLimit;
        voucher.UsageLimitPerUser = request.UsageLimitPerUser;
        voucher.IsActive = request.IsActive;
        voucher.UpdatedAt = DateTime.UtcNow;

        await _voucherRepository.UpdateAsync(voucher, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<VoucherResponseDto>.Success(MapToDto(voucher, DateTime.UtcNow));
    }

    private async Task<Restaurant?> GetApprovedRestaurantForUserAsync(Guid userId)
    {
        var restaurant = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        return restaurant?.ApplicationStatus == RestaurantApplicationStatus.Approved ? restaurant : null;
    }

    private static (string ErrorCode, string Message)? ValidateVoucherFields(
        string title,
        VoucherDiscountType discountType,
        decimal discountValue,
        decimal? maxDiscountAmount,
        decimal minOrderAmount,
        DateTime startAt,
        DateTime endAt,
        int? usageLimit,
        int usageLimitPerUser)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 3)
            return ("INVALID_TITLE", "Tiêu đề khuyến mãi phải có ít nhất 3 ký tự.");

        if (discountType == VoucherDiscountType.Percentage)
        {
            if (discountValue <= 0 || discountValue > 100)
                return ("INVALID_DISCOUNT_VALUE", "Phần trăm giảm giá phải nằm trong khoảng 1% đến 100%.");
        }
        else if (discountType == VoucherDiscountType.FixedAmount)
        {
            if (discountValue <= 0)
                return ("INVALID_DISCOUNT_VALUE", "Số tiền giảm giá phải lớn hơn 0.");
        }
        else if (discountType == VoucherDiscountType.FreeShip)
        {
            if (discountValue < 0)
                return ("INVALID_DISCOUNT_VALUE", "Giá trị hỗ trợ phí ship không được âm.");
        }

        if (maxDiscountAmount.HasValue && maxDiscountAmount.Value <= 0)
            return ("INVALID_MAX_DISCOUNT", "Mức giảm tối đa phải lớn hơn 0.");

        if (minOrderAmount < 0)
            return ("INVALID_MIN_ORDER", "Giá trị đơn tối thiểu không được âm.");

        if (ToUtc(endAt) <= ToUtc(startAt))
            return ("INVALID_DATE_RANGE", "Thời gian kết thúc phải sau thời gian bắt đầu.");

        if (usageLimit.HasValue && usageLimit.Value <= 0)
            return ("INVALID_USAGE_LIMIT", "Tổng số lượt sử dụng phải lớn hơn 0.");

        if (usageLimitPerUser <= 0)
            return ("INVALID_USER_LIMIT", "Giới hạn lượt dùng mỗi khách phải ít nhất là 1.");

        return null;
    }

    private static (string ErrorCode, string Message)? EvaluateEligibility(
        Entities.Voucher voucher,
        Guid restaurantId,
        decimal subtotal,
        DateTime utcNow,
        int userUsedCount,
        bool hasExistingOrder)
    {
        if (!voucher.IsActive)
            return ("VOUCHER_INACTIVE", "Mã khuyến mãi hiện đang tạm dừng.");

        if (utcNow < voucher.StartAt)
            return ("VOUCHER_NOT_STARTED", "Mã khuyến mãi chưa đến thời gian áp dụng.");

        if (utcNow > voucher.EndAt)
            return ("VOUCHER_EXPIRED", "Mã khuyến mãi đã hết hạn.");

        if (voucher.Scope == VoucherScope.Restaurant && voucher.RestaurantId != restaurantId)
            return ("VOUCHER_WRONG_RESTAURANT", "Mã khuyến mãi không áp dụng cho nhà hàng này.");

        if (voucher.UsageLimit.HasValue && voucher.UsedCount >= voucher.UsageLimit.Value)
            return ("VOUCHER_USAGE_LIMIT_REACHED", "Mã khuyến mãi đã hết lượt sử dụng.");

        if (userUsedCount >= voucher.UsageLimitPerUser)
            return ("VOUCHER_USER_LIMIT_REACHED", "Bạn đã sử dụng hết lượt áp dụng cho mã này.");

        if (voucher.FirstOrderOnly && hasExistingOrder)
            return ("VOUCHER_FIRST_ORDER_ONLY", "Mã này chỉ áp dụng cho đơn hàng đầu tiên.");

        if (subtotal < voucher.MinOrderAmount)
        {
            var missing = voucher.MinOrderAmount - subtotal;
            return (
                "VOUCHER_MIN_ORDER_NOT_MET",
                $"Đơn tối thiểu {voucher.MinOrderAmount:N0}đ (cần thêm {missing:N0}đ).");
        }

        return null;
    }

    private static string NormalizeCode(string? code) =>
        (code ?? string.Empty).Trim().ToUpperInvariant();

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string ComputeStatus(Entities.Voucher voucher, DateTime utcNow)
    {
        if (!voucher.IsActive) return "Paused";
        if (utcNow > voucher.EndAt) return "Expired";
        if (voucher.UsageLimit.HasValue && voucher.UsedCount >= voucher.UsageLimit.Value) return "Depleted";
        if (utcNow < voucher.StartAt) return "Upcoming";
        return "Active";
    }

    private static VoucherResponseDto MapToDto(Entities.Voucher voucher, DateTime utcNow) => new()
    {
        Id = voucher.Id,
        Code = voucher.Code,
        Title = voucher.Title,
        Description = voucher.Description,
        Scope = voucher.Scope,
        RestaurantId = voucher.RestaurantId,
        RestaurantName = voucher.Restaurant?.Name,
        DiscountType = voucher.DiscountType,
        DiscountValue = voucher.DiscountValue,
        MaxDiscountAmount = voucher.MaxDiscountAmount,
        MinOrderAmount = voucher.MinOrderAmount,
        FirstOrderOnly = voucher.FirstOrderOnly,
        StartAt = voucher.StartAt,
        EndAt = voucher.EndAt,
        UsageLimit = voucher.UsageLimit,
        UsedCount = voucher.UsedCount,
        UsageLimitPerUser = voucher.UsageLimitPerUser,
        IsActive = voucher.IsActive,
        Status = ComputeStatus(voucher, utcNow),
        CreatedAt = voucher.CreatedAt
    };
}
