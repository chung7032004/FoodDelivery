using FoodDelivery.Common;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces.IModifiers;

namespace FoodDelivery.Service.Implements.Modifiers;

public sealed class ModifierManagementService : IModifierManagementService
{
    private readonly IModifierRepository _modifierRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ModifierManagementService(
        IModifierRepository modifierRepository,
        IRestaurantRepository restaurantRepository,
        IStaffRepository staffRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork)
    {
        _modifierRepository = modifierRepository;
        _restaurantRepository = restaurantRepository;
        _staffRepository = staffRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<List<ModifierGroupDto>>> GetPublicModifiersForProductAsync(
        Guid productId,
        CancellationToken ct = default)
    {
        var groups = await _modifierRepository.GetActiveGroupsForProductAsync(productId, ct);
        return Result<List<ModifierGroupDto>>.Success(groups.Select(g => MapGroup(g, includeCost: false)).ToList());
    }

    public async Task<Result<List<ModifierGroupDto>>> GetRestaurantGroupsAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden<List<ModifierGroupDto>>("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var groups = await _modifierRepository.GetByRestaurantIdAsync(restaurantId.Value, ct);
        return Result<List<ModifierGroupDto>>.Success(groups.Select(g => MapGroup(g, includeCost: true)).ToList());
    }

    public async Task<Result<ModifierGroupDto>> CreateGroupAsync(
        Guid userId,
        SaveModifierGroupRequest request,
        CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden<ModifierGroupDto>("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var validation = ValidateGroupRequest(request);
        if (!validation.IsSuccess)
            return Result<ModifierGroupDto>.Failure(validation.ErrorCode!, validation.Message!, validation.StatusCode);

        var (minSelect, maxSelect) = NormalizeSelectionBounds(request);
        var now = DateTime.UtcNow;

        var group = new ModifierGroup
        {
            Id = Guid.NewGuid(),
            RestaurantId = restaurantId.Value,
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            SelectionType = request.SelectionType,
            IsRequired = request.IsRequired,
            MinSelect = minSelect,
            MaxSelect = maxSelect,
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive,
            CreatedAt = now,
            Options = request.Options.Select((opt, idx) => new ModifierOption
            {
                Id = Guid.NewGuid(),
                Name = opt.Name.Trim(),
                PriceDelta = opt.PriceDelta,
                CostDelta = opt.CostDelta,
                IsAvailable = opt.IsAvailable,
                DisplayOrder = opt.DisplayOrder > 0 ? opt.DisplayOrder : idx,
                CreatedAt = now
            }).ToList()
        };

        await _modifierRepository.AddGroupAsync(group, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return Result<ModifierGroupDto>.Success(MapGroup(group, includeCost: true));
    }

    public async Task<Result<ModifierGroupDto>> UpdateGroupAsync(
        Guid userId,
        Guid groupId,
        SaveModifierGroupRequest request,
        CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden<ModifierGroupDto>("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var group = await _modifierRepository.GetGroupByIdAsync(groupId, ct);
        if (group is null)
            return HttpErrors.NotFound<ModifierGroupDto>("MODIFIER_GROUP_NOT_FOUND", "Không tìm thấy nhóm tùy chọn.");
        if (group.RestaurantId != restaurantId.Value)
            return HttpErrors.Forbidden<ModifierGroupDto>("FORBIDDEN", "Bạn không có quyền chỉnh sửa nhóm tùy chọn này.");

        var validation = ValidateGroupRequest(request);
        if (!validation.IsSuccess)
            return Result<ModifierGroupDto>.Failure(validation.ErrorCode!, validation.Message!, validation.StatusCode);

        var (minSelect, maxSelect) = NormalizeSelectionBounds(request);
        var now = DateTime.UtcNow;

        group.Name = request.Name.Trim();
        group.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        group.SelectionType = request.SelectionType;
        group.IsRequired = request.IsRequired;
        group.MinSelect = minSelect;
        group.MaxSelect = maxSelect;
        group.DisplayOrder = request.DisplayOrder;
        group.IsActive = request.IsActive;
        group.UpdatedAt = now;

        var incomingIds = request.Options
            .Where(o => o.Id.HasValue && o.Id.Value != Guid.Empty)
            .Select(o => o.Id!.Value)
            .ToHashSet();

        // Remove deleted options
        var toRemove = group.Options.Where(o => !incomingIds.Contains(o.Id)).ToList();
        foreach (var removed in toRemove)
            group.Options.Remove(removed);

        // Update existing or add new options
        var existingMap = group.Options.ToDictionary(o => o.Id);
        for (var i = 0; i < request.Options.Count; i++)
        {
            var optReq = request.Options[i];
            if (optReq.Id.HasValue && existingMap.TryGetValue(optReq.Id.Value, out var existing))
            {
                existing.Name = optReq.Name.Trim();
                existing.PriceDelta = optReq.PriceDelta;
                existing.CostDelta = optReq.CostDelta;
                existing.IsAvailable = optReq.IsAvailable;
                existing.DisplayOrder = optReq.DisplayOrder > 0 ? optReq.DisplayOrder : i;
                existing.UpdatedAt = now;
            }
            else
            {
                group.Options.Add(new ModifierOption
                {
                    Id = Guid.NewGuid(),
                    ModifierGroupId = group.Id,
                    Name = optReq.Name.Trim(),
                    PriceDelta = optReq.PriceDelta,
                    CostDelta = optReq.CostDelta,
                    IsAvailable = optReq.IsAvailable,
                    DisplayOrder = optReq.DisplayOrder > 0 ? optReq.DisplayOrder : i,
                    CreatedAt = now
                });
            }
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return Result<ModifierGroupDto>.Success(MapGroup(group, includeCost: true));
    }

    public async Task<Result> DeleteGroupAsync(Guid userId, Guid groupId, CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var group = await _modifierRepository.GetGroupByIdAsync(groupId, ct);
        if (group is null)
            return HttpErrors.NotFound("MODIFIER_GROUP_NOT_FOUND", "Không tìm thấy nhóm tùy chọn.");
        if (group.RestaurantId != restaurantId.Value)
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không có quyền xóa nhóm tùy chọn này.");

        await _modifierRepository.RemoveGroupAsync(group, ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<ModifierOptionDto>> ToggleOptionAvailabilityAsync(
        Guid userId,
        Guid optionId,
        CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden<ModifierOptionDto>("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var option = await _modifierRepository.GetOptionByIdAsync(optionId, ct);
        if (option is null)
            return HttpErrors.NotFound<ModifierOptionDto>("MODIFIER_OPTION_NOT_FOUND", "Không tìm thấy tùy chọn.");
        if (option.ModifierGroup.RestaurantId != restaurantId.Value)
            return HttpErrors.Forbidden<ModifierOptionDto>("FORBIDDEN", "Bạn không có quyền chỉnh sửa tùy chọn này.");

        option.IsAvailable = !option.IsAvailable;
        option.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync(ct);

        return Result<ModifierOptionDto>.Success(MapOption(option, includeCost: true));
    }

    public async Task<Result<ModifierGroupDto>> AssignProductsAsync(
        Guid userId,
        Guid groupId,
        AssignModifierGroupProductsRequest request,
        CancellationToken ct = default)
    {
        var restaurantId = await ResolveManagedRestaurantIdAsync(userId);
        if (!restaurantId.HasValue)
            return HttpErrors.Forbidden<ModifierGroupDto>("FORBIDDEN", "Bạn chưa được gắn với nhà hàng nào.");

        var group = await _modifierRepository.GetGroupByIdAsync(groupId, ct);
        if (group is null)
            return HttpErrors.NotFound<ModifierGroupDto>("MODIFIER_GROUP_NOT_FOUND", "Không tìm thấy nhóm tùy chọn.");
        if (group.RestaurantId != restaurantId.Value)
            return HttpErrors.Forbidden<ModifierGroupDto>("FORBIDDEN", "Bạn không có quyền gán sản phẩm cho nhóm này.");

        var requestedIds = (request.ProductIds ?? new List<Guid>())
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (requestedIds.Count > 0)
        {
            var products = await _productRepository.GetByIdsAsync(requestedIds);
            if (products.Count != requestedIds.Count || products.Any(p => p.RestaurantId != restaurantId.Value))
            {
                return HttpErrors.BadRequest<ModifierGroupDto>(
                    "INVALID_PRODUCT_ASSIGNMENT",
                    "Chỉ có thể gán nhóm tùy chọn cho các món thuộc nhà hàng của bạn.");
            }
        }

        await _modifierRepository.ReplaceGroupProductAssignmentsAsync(groupId, requestedIds, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        var refreshed = await _modifierRepository.GetGroupByIdAsync(groupId, ct);
        return Result<ModifierGroupDto>.Success(MapGroup(refreshed!, includeCost: true));
    }

    private async Task<Guid?> ResolveManagedRestaurantIdAsync(Guid userId)
    {
        var owned = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        if (owned is not null)
            return owned.Id;

        var staff = await _staffRepository.GetStaffByUserId(userId);
        return staff?.RestaurantId;
    }

    private static Result ValidateGroupRequest(SaveModifierGroupRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return HttpErrors.BadRequest("MODIFIER_GROUP_NAME_REQUIRED", "Tên nhóm tùy chọn không được để trống.");

        if (request.Options is null || request.Options.Count == 0)
            return HttpErrors.BadRequest("MODIFIER_OPTIONS_REQUIRED", "Nhóm tùy chọn phải có ít nhất 1 lựa chọn.");

        if (request.Options.Any(o => string.IsNullOrWhiteSpace(o.Name)))
            return HttpErrors.BadRequest("MODIFIER_OPTION_NAME_REQUIRED", "Tên tùy chọn không được để trống.");

        if (request.Options.Any(o => o.PriceDelta < 0 || (o.CostDelta.HasValue && o.CostDelta.Value < 0)))
            return HttpErrors.BadRequest("MODIFIER_PRICE_INVALID", "Giá cộng thêm và giá vốn phải >= 0.");

        return Result.Success();
    }

    private static (int MinSelect, int MaxSelect) NormalizeSelectionBounds(SaveModifierGroupRequest request)
    {
        if (request.SelectionType == ModifierSelectionType.Single)
        {
            var min = request.IsRequired ? 1 : 0;
            return (min, 1);
        }

        var multiMin = request.IsRequired ? Math.Max(1, request.MinSelect) : Math.Max(0, request.MinSelect);
        var multiMax = Math.Max(multiMin, request.MaxSelect <= 0 ? request.Options.Count : request.MaxSelect);
        return (multiMin, Math.Min(multiMax, request.Options.Count));
    }

    private static ModifierGroupDto MapGroup(ModifierGroup group, bool includeCost) => new()
    {
        Id = group.Id,
        RestaurantId = group.RestaurantId,
        Name = group.Name,
        Description = group.Description,
        SelectionType = group.SelectionType,
        IsRequired = group.IsRequired,
        MinSelect = group.MinSelect,
        MaxSelect = group.MaxSelect,
        DisplayOrder = group.DisplayOrder,
        IsActive = group.IsActive,
        Options = group.Options
            .OrderBy(o => o.DisplayOrder)
            .ThenBy(o => o.Name)
            .Select(o => MapOption(o, includeCost))
            .ToList(),
        AssignedProductIds = group.ProductModifierGroups
            .Select(pmg => pmg.ProductId)
            .Distinct()
            .ToList()
    };

    private static ModifierOptionDto MapOption(ModifierOption option, bool includeCost) => new()
    {
        Id = option.Id,
        ModifierGroupId = option.ModifierGroupId,
        Name = option.Name,
        PriceDelta = option.PriceDelta,
        CostDelta = includeCost ? option.CostDelta : null,
        IsAvailable = option.IsAvailable,
        DisplayOrder = option.DisplayOrder
    };
}
