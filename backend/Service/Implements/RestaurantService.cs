using System.Text.RegularExpressions;
using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Restaurant;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.ISearch;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoodDelivery.Service.Implementations;
public class RestaurantService : IRestaurantService
{
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IUserRepository _userRepository;
    private readonly IRoleRepository _roleRepository;
    private readonly INotificationService _notificationService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPermissionService? _permissionService;
    private readonly IProductSearchTextSyncService? _productSearchTextSyncService;
    private readonly ILogger<RestaurantService> _logger;

    public RestaurantService(
        IRestaurantRepository restaurantRepository,
        IUserRepository userRepository,
        IRoleRepository roleRepository,
        INotificationService notificationService,
        IUnitOfWork unitOfWork,
        IPermissionService? permissionService = null,
        IProductSearchTextSyncService? productSearchTextSyncService = null,
        ILogger<RestaurantService>? logger = null)
    {
        _restaurantRepository = restaurantRepository;
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _notificationService = notificationService;
        _unitOfWork = unitOfWork;
        _permissionService = permissionService;
        _productSearchTextSyncService = productSearchTextSyncService;
        _logger = logger ?? NullLogger<RestaurantService>.Instance;
    }

    private async Task NotifyAdminsAsync(string restaurantName)
    {
        try
        {
            var admins = await _userRepository.GetUsersByRoleAsync("admin");
            foreach (var admin in admins)
            {
                await _notificationService.CreateNotificationAsync(admin.Id, new NotificationRequest
                {
                    Title = "Hồ sơ nhà hàng mới",
                    Message = $"Nhà hàng {restaurantName} đã gửi hồ sơ đăng ký và đang chờ duyệt.",
                    Type = (int)NotificationType.SYSTEM,
                    Link = "/admin/restaurants"
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify admins about restaurant application for RestaurantName={RestaurantName}", restaurantName);
        }
    }

    // Helper: lấy quán của user đang đăng nhập
    private async Task<Restaurant?> GetRestaurantOfUser(Guid userId)
    {
        var restaurant = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        return restaurant?.ApplicationStatus == RestaurantApplicationStatus.Approved ? restaurant : null;
    }

    private bool ComputeIsOperating(Restaurant restaurant)
    {
        if (restaurant.OpenTime == restaurant.CloseTime)
            return true;

        var now = DateTime.UtcNow.AddHours(7).TimeOfDay;
        if (restaurant.OpenTime < restaurant.CloseTime)
            return now >= restaurant.OpenTime && now <= restaurant.CloseTime;
        return now >= restaurant.OpenTime || now <= restaurant.CloseTime;
    }

    public async Task<Result<RestaurantProfileDto>> GetMyRestaurantAsync(Guid userId)
    {
        var restaurant = await GetRestaurantOfUser(userId);
        if (restaurant == null)
            return HttpErrors.NotFound<RestaurantProfileDto>("RESTAURANT_NOT_FOUND", "Bạn chưa được gán vào quán nào.");

        var response = new RestaurantProfileDto
        {
            Id = restaurant.Id,
            Name = restaurant.Name,
            Address = restaurant.Address,
            Phone = restaurant.Phone,
            OpenTime = restaurant.OpenTime,
            CloseTime = restaurant.CloseTime,
            IsOpen = restaurant.IsOpen,
            ClosingMessage = restaurant.ClosingMessage,
            Latitude = restaurant.Latitude,
            Longitude = restaurant.Longitude
        };
        return Result<RestaurantProfileDto>.Success(response);
    }

    public async Task<Result<PublicRestaurantProfileDto>> GetPublicRestaurantAsync(Guid restaurantId)
    {
        var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
        if (restaurant == null || restaurant.ApplicationStatus != RestaurantApplicationStatus.Approved)
            return HttpErrors.NotFound<PublicRestaurantProfileDto>("RESTAURANT_NOT_FOUND", "Không tìm thấy nhà hàng.");

        var (averageRating, reviewCount) = await _restaurantRepository.GetReviewSummaryAsync(restaurantId);
        return Result<PublicRestaurantProfileDto>.Success(new PublicRestaurantProfileDto
        {
            Id = restaurant.Id,
            Name = restaurant.Name,
            Address = restaurant.Address,
            Phone = restaurant.Phone,
            IsOpen = restaurant.IsOpen,
            ClosingMessage = restaurant.ClosingMessage,
            OpenTime = restaurant.OpenTime,
            CloseTime = restaurant.CloseTime,
            Latitude = restaurant.Latitude,
            Longitude = restaurant.Longitude,
            AverageRating = averageRating,
            ReviewCount = reviewCount
        });
    }

    public async Task<Result<RestaurantStatusResponse>> GetStatusRestaurantAsync(Guid userId)
    {
        var restaurant = await GetRestaurantOfUser(userId);
        if (restaurant == null)
            return HttpErrors.NotFound<RestaurantStatusResponse>("RESTAURANT_NOT_FOUND", "Bạn chưa được gán vào quán nào.");

        var response = new RestaurantStatusResponse
        {
            IsOpen = restaurant.IsOpen,
            ClosingMessage = restaurant.ClosingMessage,
            UpdatedAt = restaurant.UpdatedAt,
        };
        return Result<RestaurantStatusResponse>.Success(response);
    }

    public async Task<Result> OpenRestaurantAsync(Guid userId)
    {
        var restaurant = await GetRestaurantOfUser(userId);
        if (restaurant == null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Bạn chưa được gán vào quán nào.");
        if (restaurant.IsOpen)
            return HttpErrors.BadRequest("RESTAURANT_ALREADY_OPEN", "Quán đang mở.");

        restaurant.IsOpen = true;
        restaurant.ClosingMessage = null;
        restaurant.UpdatedAt = DateTime.UtcNow;
        await _restaurantRepository.UpdateAsync(restaurant);
        await _unitOfWork.SaveChangesAsync();
        if (_permissionService is not null)
            await _permissionService.InvalidateCacheAsync(restaurant.OwnerId);
        return Result.Success();
    }

    public async Task<Result> CloseRestaurantAsync(Guid userId, CloseRestaurantRequest request)
    {
        var restaurant = await GetRestaurantOfUser(userId);
        if (restaurant == null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Bạn chưa được gán vào quán nào.");
        if (!restaurant.IsOpen)
            return HttpErrors.BadRequest("RESTAURANT_ALREADY_CLOSE", "Quán đang đóng.");

        restaurant.IsOpen = false;
        restaurant.ClosingMessage = request.ClosingMessage;
        restaurant.UpdatedAt = DateTime.UtcNow;
        await _restaurantRepository.UpdateAsync(restaurant);
        await _unitOfWork.SaveChangesAsync();
        if (_permissionService is not null)
            await _permissionService.InvalidateCacheAsync(restaurant.OwnerId);
        return Result.Success();
    }

    public async Task<Result> UpdateRestaurantAsync(Guid userId, UpdateRestaurantProfileRequest request)
    {
        var restaurant = await GetRestaurantOfUser(userId);
        if (restaurant == null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Bạn chưa được gán vào quán nào.");
        var phone = request?.Phone?.Trim() ?? string.Empty;
        if (request == null
            || string.IsNullOrWhiteSpace(request.Name)
            || request.Name.Trim().Length < 2
            || request.Name.Trim().Length > 120
            || string.IsNullOrWhiteSpace(request.Address)
            || request.Address.Trim().Length < 5
            || request.Address.Trim().Length > 300
            || !Regex.IsMatch(phone, @"^0\d{9}$")
            || !double.IsFinite(request.Latitude)
            || request.Latitude < -90
            || request.Latitude > 90
            || !double.IsFinite(request.Longitude)
            || request.Longitude < -180
            || request.Longitude > 180
            || request.OpenTime < TimeSpan.Zero
            || request.OpenTime >= TimeSpan.FromDays(1)
            || request.CloseTime < TimeSpan.Zero
            || request.CloseTime >= TimeSpan.FromDays(1)
            || request.OpenTime == request.CloseTime)
            return HttpErrors.BadRequest("INVALID_INPUT", "Thông tin nhà hàng không hợp lệ.");

        var trimmedName = request.Name.Trim();
        var nameChanged = !string.Equals(restaurant.Name, trimmedName, StringComparison.Ordinal);
        restaurant.Name = trimmedName;
        restaurant.Address = request.Address.Trim();
        restaurant.Phone = phone;
        restaurant.Latitude = request.Latitude;
        restaurant.Longitude = request.Longitude;
        restaurant.OpenTime = request.OpenTime;
        restaurant.CloseTime = request.CloseTime;
        restaurant.UpdatedAt = DateTime.UtcNow;
        await _restaurantRepository.UpdateAsync(restaurant);
        await _unitOfWork.SaveChangesAsync();
        if (nameChanged && _productSearchTextSyncService is not null)
            await _productSearchTextSyncService.SyncForRestaurantAsync(restaurant.Id);
        if (_permissionService is not null)
            await _permissionService.InvalidateCacheAsync(restaurant.OwnerId);
        return Result.Success();
    }

    public async Task<Result> RegisterRestaurantAsync(Guid userId, RegisterRestaurantRequest request)
    {
        if (request == null
            || string.IsNullOrWhiteSpace(request.Name)
            || string.IsNullOrWhiteSpace(request.Address)
            || string.IsNullOrWhiteSpace(request.Phone))
            return HttpErrors.BadRequest("INVALID_INPUT", "Thông tin quán không hợp lệ.");

        if (!Regex.IsMatch(request.Phone, @"^0\d{9}$"))
            return HttpErrors.BadRequest("INVALID_PHONE", "Số điện thoại phải bắt đầu bằng 0 và có đúng 10 chữ số.");

        if (request.OpenTime == request.CloseTime)
            return HttpErrors.BadRequest("INVALID_TIME", "Giờ mở cửa và đóng cửa không được giống nhau.");

        var user = await _userRepository.GetUserByIdWithRoleAsync(userId);
        if(user == null){
            return HttpErrors.NotFound("USER_NOT_FOUND", "Người dùng không tồn tại.");
        }

        var existingRestaurant = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        if (existingRestaurant != null && existingRestaurant.ApplicationStatus != RestaurantApplicationStatus.Rejected)
        {
            if (existingRestaurant.ApplicationStatus == RestaurantApplicationStatus.Pending)
            {
                _userRepository.RemoveUserRoles(user.UserRoles.Where(userRole => userRole.RoleId == RoleIds.RestaurantOwner));
                await _unitOfWork.SaveChangesAsync();
            }
            return HttpErrors.BadRequest("ALREADY_HAS_RESTAURANT", "Bạn đã có hồ sơ đang chờ hoặc đã được duyệt.");
        }

        if (existingRestaurant != null)
        {
            existingRestaurant.Name = request.Name.Trim();
            existingRestaurant.Address = request.Address.Trim();
            existingRestaurant.Phone = request.Phone.Trim();
            existingRestaurant.Latitude = request.Latitude;
            existingRestaurant.Longitude = request.Longitude;
            existingRestaurant.OpenTime = request.OpenTime;
            existingRestaurant.CloseTime = request.CloseTime;
            existingRestaurant.ApplicationStatus = RestaurantApplicationStatus.Pending;
            existingRestaurant.RejectionReason = null;
            existingRestaurant.ReviewedAt = null;
            existingRestaurant.ReviewedByAdminId = null;
            existingRestaurant.IsOpen = false;
            existingRestaurant.UpdatedAt = DateTime.UtcNow;
            _userRepository.RemoveUserRoles(user.UserRoles.Where(userRole => userRole.RoleId == RoleIds.RestaurantOwner));
            await _restaurantRepository.UpdateAsync(existingRestaurant);
            await _unitOfWork.SaveChangesAsync();
            await NotifyAdminsAsync(existingRestaurant.Name);
            return Result.Success();
        }
        
        await using var transaction = await _unitOfWork.BeginTransactionAsync();
        try{
            // Tạo restaurant
            var restaurant = new Restaurant
            {
                OwnerId        = userId,
                Name            = request.Name.Trim(),
                Address         = request.Address.Trim(),
                Phone           = request.Phone.Trim(),
                OpenTime        = request.OpenTime,
                CloseTime       = request.CloseTime,
                Latitude        = request.Latitude, 
                Longitude       = request.Longitude,
                ApplicationStatus = RestaurantApplicationStatus.Pending,
                IsOpen          = false,
                ClosingMessage  = null,
                CreatedAt       = DateTime.UtcNow,
                UpdatedAt       = DateTime.UtcNow
            };
            await _restaurantRepository.AddAsync(restaurant);
            _userRepository.RemoveUserRoles(user.UserRoles.Where(userRole => userRole.RoleId == RoleIds.RestaurantOwner));
            await _unitOfWork.SaveChangesAsync();
            await transaction.CommitAsync();
            await NotifyAdminsAsync(restaurant.Name);
            return Result.Success();
        } 
        catch(Exception ex){
            await transaction.RollbackAsync();
            return HttpErrors.InternalServerError("REGISTRATION_FAILED", "Đăng ký quán thất bại: " + ex.Message);
        }
    }

    public async Task<Result<MyRestaurantApplicationResponse>> GetMyApplicationAsync(Guid userId)
    {
        var restaurant = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        if (restaurant == null)
            return Result<MyRestaurantApplicationResponse>.Success(new MyRestaurantApplicationResponse { HasApplication = false });

        return Result<MyRestaurantApplicationResponse>.Success(new MyRestaurantApplicationResponse
        {
            HasApplication = true,
            Application = MapApplication(restaurant)
        });
    }

    public async Task<Result<PagedResponse<RestaurantApplicationResponse>>> GetRestaurantsForAdminAsync(int page, int pageSize, RestaurantApplicationStatus? status)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var (items, totalCount) = await _restaurantRepository.GetAllForAdminAsync(page, pageSize, status);
        var data = items.Select(MapApplication).ToList();
        var meta = new PaginationMeta(page, pageSize, totalCount, (int)Math.Ceiling((double)totalCount / pageSize));
        return Result<PagedResponse<RestaurantApplicationResponse>>.Success(new PagedResponse<RestaurantApplicationResponse>(data, meta));
    }

    public async Task<Result> ReviewRestaurantApplicationAsync(Guid restaurantId, Guid adminId, ReviewRestaurantRequest request)
    {
        var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
        if (restaurant == null)
            return HttpErrors.NotFound("RESTAURANT_NOT_FOUND", "Không tìm thấy hồ sơ nhà hàng.");
        if (restaurant.ApplicationStatus != RestaurantApplicationStatus.Pending)
            return HttpErrors.BadRequest("APPLICATION_ALREADY_REVIEWED", "Hồ sơ này đã được xử lý.");
        if (!request.IsApproved && string.IsNullOrWhiteSpace(request.RejectReason))
            return HttpErrors.BadRequest("REJECT_REASON_REQUIRED", "Vui lòng nhập lý do từ chối.");

        if (request.IsApproved)
        {
            var user = await _userRepository.GetUserByIdWithRoleAsync(restaurant.OwnerId);
            if (user == null)
                return HttpErrors.NotFound("USER_NOT_FOUND", "Không tìm thấy chủ nhà hàng.");
            if (!user.UserRoles.Any(userRole => userRole.RoleId == RoleIds.RestaurantOwner))
            {
                var role = await _roleRepository.GetByIdAsync(RoleIds.RestaurantOwner);
                if (role == null)
                    return HttpErrors.NotFound("ROLE_NOT_FOUND", "Không tìm thấy quyền RestaurantOwner.");
                await _userRepository.AddUserRoleAsync(new UserRole { UserId = restaurant.OwnerId, RoleId = role.Id });
            }
            restaurant.ApplicationStatus = RestaurantApplicationStatus.Approved;
            restaurant.RejectionReason = null;
        }
        else
        {
            var user = await _userRepository.GetUserByIdWithRoleAsync(restaurant.OwnerId);
            if (user != null)
                _userRepository.RemoveUserRoles(user.UserRoles.Where(userRole => userRole.RoleId == RoleIds.RestaurantOwner));
            restaurant.ApplicationStatus = RestaurantApplicationStatus.Rejected;
            restaurant.RejectionReason = request.RejectReason!.Trim();
        }

        restaurant.ReviewedAt = DateTime.UtcNow;
        restaurant.ReviewedByAdminId = adminId;
        restaurant.UpdatedAt = DateTime.UtcNow;
        await _restaurantRepository.UpdateAsync(restaurant);
        await _unitOfWork.SaveChangesAsync();
        if (_permissionService is not null)
            await _permissionService.InvalidateCacheAsync(restaurant.OwnerId);
        await _notificationService.CreateNotificationAsync(restaurant.OwnerId, new NotificationRequest
        {
            Title = request.IsApproved ? "Hồ sơ nhà hàng đã được duyệt" : "Hồ sơ nhà hàng bị từ chối",
            Message = request.IsApproved
                ? $"Hồ sơ nhà hàng {restaurant.Name} đã được duyệt. Bạn có thể bắt đầu quản lý quán."
                : $"Hồ sơ nhà hàng {restaurant.Name} bị từ chối. Lý do: {restaurant.RejectionReason}",
            Type = (int)NotificationType.SYSTEM,
            Link = "/restaurant"
        });
        return Result.Success();
    }

    private static RestaurantApplicationResponse MapApplication(Restaurant restaurant) => new()
    {
        RestaurantId = restaurant.Id,
        OwnerId = restaurant.OwnerId,
        OwnerName = restaurant.Owner?.FullName ?? string.Empty,
        OwnerEmail = restaurant.Owner?.Email ?? string.Empty,
        OwnerPhone = restaurant.Owner?.Phone ?? string.Empty,
        Name = restaurant.Name,
        Address = restaurant.Address,
        Phone = restaurant.Phone,
        Latitude = restaurant.Latitude,
        Longitude = restaurant.Longitude,
        OpenTime = restaurant.OpenTime,
        CloseTime = restaurant.CloseTime,
        IsOpen = restaurant.IsOpen,
        ApplicationStatus = restaurant.ApplicationStatus,
        RejectionReason = restaurant.RejectionReason,
        CreatedAt = restaurant.CreatedAt,
        ReviewedAt = restaurant.ReviewedAt
    };
}
