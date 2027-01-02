using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Account;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoodDelivery.Service.Implements;

public class UserRoleAccessService : IUserRoleAccessService
{
    private static readonly HashSet<string> RestrictableRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shipper",
        "RestaurantOwner"
    };

    private readonly IUserRoleAccessRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationService _notificationService;
    private readonly IPermissionService? _permissionService;
    private readonly ILogger<UserRoleAccessService> _logger;

    public UserRoleAccessService(
        IUserRoleAccessRepository repository,
        IUnitOfWork unitOfWork,
        INotificationService notificationService,
        IPermissionService? permissionService = null,
        ILogger<UserRoleAccessService>? logger = null)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _notificationService = notificationService;
        _permissionService = permissionService;
        _logger = logger ?? NullLogger<UserRoleAccessService>.Instance;
    }

    public async Task<Result> SuspendRoleAsync(Guid userId, Guid adminId, string roleName, SuspendUserRoleRequest request)
    {
        if (!RestrictableRoles.Contains(roleName))
            return HttpErrors.BadRequest("ROLE_NOT_RESTRICTABLE", "Chỉ có thể thu hồi quyền Shipper hoặc RestaurantOwner.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 5 || request.Reason.Trim().Length > 500)
            return HttpErrors.BadRequest("INVALID_REASON", "Lý do thu hồi quyền phải từ 5 đến 500 ký tự.");

        var canonicalRoleName = RestrictableRoles.Single(name => name.Equals(roleName, StringComparison.OrdinalIgnoreCase));
        var user = await _repository.GetUserWithRolesAsync(userId);
        if (user == null)
            return HttpErrors.NotFound("USER_NOT_FOUND", "Không tìm thấy tài khoản.");
        if (user.UserRoles.Any(userRole => userRole.RoleId == RoleIds.Admin))
            return HttpErrors.BadRequest("ADMIN_ROLE_PROTECTED", "Không thể thu hồi quyền của tài khoản quản trị.");

        var role = await _repository.GetRoleByNameAsync(canonicalRoleName);
        if (role == null)
            return HttpErrors.NotFound("ROLE_NOT_FOUND", "Không tìm thấy vai trò.");
        if (!user.UserRoles.Any(userRole => userRole.RoleId == role.Id))
            return HttpErrors.BadRequest("ROLE_NOT_ASSIGNED", "Tài khoản hiện không có vai trò này.");
        if (await _repository.HasActiveRestrictionAsync(userId, role.Id))
            return HttpErrors.BadRequest("ROLE_ALREADY_RESTRICTED", "Vai trò này đã bị thu hồi.");

        if (role.Name == "Shipper")
        {
            var shipper = await _repository.GetShipperByUserIdAsync(userId);
            if (shipper != null)
            {
                shipper.IsActive = false;
                shipper.IsAvailable = false;
                shipper.UpdatedAt = DateTime.UtcNow;
            }
        }
        else
        {
            var restaurant = await _repository.GetOwnedRestaurantAsync(userId);
            if (restaurant != null)
            {
                restaurant.IsOpen = false;
                restaurant.UpdatedAt = DateTime.UtcNow;
            }
        }

        _repository.RemoveUserRole(user.UserRoles.Single(userRole => userRole.RoleId == role.Id));
        await _repository.AddRestrictionAsync(new UserRoleRestriction
        {
            UserId = userId,
            RoleId = role.Id,
            RestrictedByAdminId = adminId,
            Reason = request.Reason.Trim(),
            RestrictedAt = DateTime.UtcNow,
            IsActive = true
        });
        await _unitOfWork.SaveChangesAsync();
        if (_permissionService is not null)
            await _permissionService.InvalidateCacheAsync(userId);
        await _notificationService.CreateNotificationAsync(userId, new NotificationRequest
        {
            Title = $"Quyền {canonicalRoleName} đã bị thu hồi",
            Message = $"Quyền {canonicalRoleName} của bạn đã bị thu hồi. Lý do: {request.Reason.Trim()}",
            Type = (int)NotificationType.SYSTEM,
            Link = "/account"
        });
        return Result.Success();
    }

    public async Task<Result<List<UserRoleRestrictionResponse>>> GetMyRestrictionsAsync(Guid userId)
    {
        var restrictions = await _repository.GetActiveRestrictionsAsync(userId);

        var response = restrictions.Select(restriction =>
        {
            var latestAppeal = restriction.Appeals.OrderByDescending(appeal => appeal.SubmittedAt).FirstOrDefault();
            return new UserRoleRestrictionResponse
            {
                RestrictionId = restriction.Id,
                RoleName = restriction.Role.Name,
                Reason = restriction.Reason,
                RestrictedAt = restriction.RestrictedAt,
                AppealId = latestAppeal?.Id,
                AppealReason = latestAppeal?.Reason,
                AppealStatus = latestAppeal?.Status.ToString(),
                AppealSubmittedAt = latestAppeal?.SubmittedAt,
                AppealResponse = latestAppeal?.AdminResponse
            };
        }).ToList();

        if (!response.Any(item => item.RoleName.Equals("RestaurantOwner", StringComparison.OrdinalIgnoreCase)))
        {
            var ownedRestaurant = await _repository.GetOwnedRestaurantAsync(userId);
            if (ownedRestaurant is not null
                && ownedRestaurant.ApplicationStatus == RestaurantApplicationStatus.Approved
                && !await _repository.HasUserRoleAsync(userId, RoleIds.RestaurantOwner))
            {
                response.Add(new UserRoleRestrictionResponse
                {
                    RestrictionId = ownedRestaurant.Id,
                    RoleName = "RestaurantOwner",
                    Reason = "Nhà hàng của bạn đã được duyệt nhưng tài khoản hiện chưa có quyền Chủ nhà hàng. Hãy gửi khiếu nại để admin kiểm tra và khôi phục quyền.",
                    RestrictedAt = ownedRestaurant.UpdatedAt
                });
            }
        }

        if (!response.Any(item => item.RoleName.Equals("Shipper", StringComparison.OrdinalIgnoreCase)))
        {
            var shipper = await _repository.GetShipperByUserIdAsync(userId);
            if (shipper is not null
                && shipper.Status == ShipperStatus.Approved
                && !await _repository.HasUserRoleAsync(userId, RoleIds.Shipper))
            {
                response.Add(new UserRoleRestrictionResponse
                {
                    RestrictionId = shipper.Id,
                    RoleName = "Shipper",
                    Reason = "Hồ sơ shipper của bạn đã được duyệt nhưng tài khoản hiện chưa có quyền Shipper. Hãy gửi khiếu nại để admin kiểm tra và khôi phục quyền.",
                    RestrictedAt = shipper.UpdatedAt ?? shipper.ReviewedAt ?? shipper.CreatedAt
                });
            }
        }

        return Result<List<UserRoleRestrictionResponse>>.Success(response);
    }

    public async Task<Result> SubmitAppealAsync(Guid userId, SubmitRoleAppealRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RoleName) || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Trim().Length < 10 || request.Reason.Trim().Length > 1000)
            return HttpErrors.BadRequest("INVALID_APPEAL", "Nội dung khiếu nại phải từ 10 đến 1000 ký tự.");

        var canonicalRoleName = RestrictableRoles.FirstOrDefault(name =>
            name.Equals(request.RoleName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (canonicalRoleName == null)
            return HttpErrors.BadRequest("ROLE_NOT_RESTRICTABLE", "Chỉ có thể khiếu nại quyền Shipper hoặc RestaurantOwner.");

        var restriction = await _repository.GetActiveRestrictionForAppealAsync(userId, canonicalRoleName);
        if (restriction == null)
        {
            restriction = await TryCreateMissingRoleRestrictionAsync(userId, canonicalRoleName);
            if (restriction == null)
                return HttpErrors.NotFound("ACTIVE_RESTRICTION_NOT_FOUND", "Không tìm thấy quyền đang bị thu hồi để khiếu nại.");
        }
        if (restriction.Appeals.Any(appeal => appeal.Status == RoleAppealStatus.Pending))
            return HttpErrors.BadRequest("APPEAL_ALREADY_PENDING", "Khiếu nại của quyền này đang chờ admin xử lý.");

        await _repository.AddAppealAsync(new UserRoleAppeal
        {
            RestrictionId = restriction.Id,
            Restriction = restriction,
            Reason = request.Reason.Trim(),
            SubmittedAt = DateTime.UtcNow,
            Status = RoleAppealStatus.Pending
        });
        await _unitOfWork.SaveChangesAsync();
        try
        {
            var adminUserIds = await _repository.GetAdminUserIdsAsync();
            foreach (var adminUserId in adminUserIds)
            {
                await _notificationService.CreateNotificationAsync(adminUserId, new NotificationRequest
                {
                    Title = "Khiếu nại thu hồi quyền mới",
                    Message = $"Người dùng gửi khiếu nại về quyền {canonicalRoleName}.",
                    Type = (int)NotificationType.SYSTEM,
                    Link = "/admin/role-appeals"
                });
            }
        }
        catch (Exception notificationException)
        {
            _logger.LogWarning(
                notificationException,
                "Failed to notify admins about role appeal for UserId={UserId}, Role={RoleName}",
                userId,
                canonicalRoleName);
        }
        return Result.Success();
    }

    private async Task<UserRoleRestriction?> TryCreateMissingRoleRestrictionAsync(Guid userId, string canonicalRoleName)
    {
        if (canonicalRoleName.Equals("RestaurantOwner", StringComparison.OrdinalIgnoreCase))
        {
            var ownedRestaurant = await _repository.GetOwnedRestaurantAsync(userId);
            if (ownedRestaurant is null
                || ownedRestaurant.ApplicationStatus != RestaurantApplicationStatus.Approved
                || await _repository.HasUserRoleAsync(userId, RoleIds.RestaurantOwner))
            {
                return null;
            }

            var role = await _repository.GetRoleByNameAsync("RestaurantOwner");
            if (role is null)
                return null;

            var restriction = new UserRoleRestriction
            {
                UserId = userId,
                RoleId = role.Id,
                Role = role,
                RestrictedByAdminId = ownedRestaurant.ReviewedByAdminId ?? userId,
                Reason = "Nhà hàng đã được duyệt nhưng tài khoản chưa có quyền Chủ nhà hàng (yêu cầu đồng bộ / khôi phục quyền).",
                RestrictedAt = DateTime.UtcNow,
                IsActive = true
            };
            await _repository.AddRestrictionAsync(restriction);
            return restriction;
        }

        if (canonicalRoleName.Equals("Shipper", StringComparison.OrdinalIgnoreCase))
        {
            var shipper = await _repository.GetShipperByUserIdAsync(userId);
            if (shipper is null
                || shipper.Status != ShipperStatus.Approved
                || await _repository.HasUserRoleAsync(userId, RoleIds.Shipper))
            {
                return null;
            }

            var role = await _repository.GetRoleByNameAsync("Shipper");
            if (role is null)
                return null;

            var restriction = new UserRoleRestriction
            {
                UserId = userId,
                RoleId = role.Id,
                Role = role,
                RestrictedByAdminId = shipper.ReviewedByAdminId ?? userId,
                Reason = "Hồ sơ shipper đã được duyệt nhưng tài khoản chưa có quyền Shipper (yêu cầu đồng bộ / khôi phục quyền).",
                RestrictedAt = DateTime.UtcNow,
                IsActive = true
            };
            await _repository.AddRestrictionAsync(restriction);
            return restriction;
        }

        return null;
    }

    public async Task<Result<List<AdminRoleAppealResponse>>> GetPendingAppealsAsync()
    {
        var appeals = await _repository.GetPendingAppealsAsync();
        return Result<List<AdminRoleAppealResponse>>.Success(appeals);
    }

    public async Task<Result> ReviewAppealAsync(Guid appealId, Guid adminId, ReviewRoleAppealRequest request)
    {
        if (!request.IsApproved && (string.IsNullOrWhiteSpace(request.Response) || request.Response.Trim().Length < 5))
            return HttpErrors.BadRequest("REVIEW_RESPONSE_REQUIRED", "Lý do từ chối khiếu nại phải có ít nhất 5 ký tự.");
        if (request.Response?.Trim().Length > 500)
            return HttpErrors.BadRequest("REVIEW_RESPONSE_TOO_LONG", "Phản hồi không được vượt quá 500 ký tự.");

        var appeal = await _repository.GetAppealForReviewAsync(appealId);
        if (appeal == null)
            return HttpErrors.NotFound("APPEAL_NOT_FOUND", "Không tìm thấy khiếu nại.");
        if (appeal.Status != RoleAppealStatus.Pending || !appeal.Restriction.IsActive)
            return HttpErrors.BadRequest("APPEAL_ALREADY_REVIEWED", "Khiếu nại này đã được xử lý.");

        appeal.Status = request.IsApproved ? RoleAppealStatus.Approved : RoleAppealStatus.Rejected;
        appeal.AdminResponse = request.Response?.Trim();
        appeal.ReviewedByAdminId = adminId;
        appeal.ReviewedAt = DateTime.UtcNow;

        if (request.IsApproved)
        {
            var restriction = appeal.Restriction;
            if (!await _repository.HasUserRoleAsync(restriction.UserId, restriction.RoleId))
            {
                await _repository.AddUserRoleAsync(new UserRole
                {
                    UserId = restriction.UserId,
                    RoleId = restriction.RoleId
                });
            }
            restriction.IsActive = false;

            if (restriction.Role.Name == "Shipper")
            {
                var shipper = await _repository.GetShipperByUserIdAsync(restriction.UserId);
                if (shipper != null)
                {
                    shipper.IsActive = true;
                    shipper.IsAvailable = false;
                    shipper.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        await _unitOfWork.SaveChangesAsync();
        if (request.IsApproved && _permissionService is not null)
            await _permissionService.InvalidateCacheAsync(appeal.Restriction.UserId);
        await _notificationService.CreateNotificationAsync(appeal.Restriction.UserId, new NotificationRequest
        {
            Title = request.IsApproved ? "Khiếu nại đã được chấp thuận" : "Khiếu nại đã bị từ chối",
            Message = request.IsApproved
                ? $"Khiếu nại thu hồi quyền {appeal.Restriction.Role.Name} đã được chấp thuận."
                : $"Khiếu nại thu hồi quyền {appeal.Restriction.Role.Name} đã bị từ chối. Phản hồi: {appeal.AdminResponse}",
            Type = (int)NotificationType.SYSTEM,
            Link = "/account"
        });
        return Result.Success();
    }
}
