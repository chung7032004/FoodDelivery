using FoodDelivery.DTOs.Account;
using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;

public interface IUserRoleAccessRepository
{
    Task<User?> GetUserWithRolesAsync(Guid userId);
    Task<Role?> GetRoleByNameAsync(string roleName);
    Task<bool> HasActiveRestrictionAsync(Guid userId, Guid roleId);
    Task<Shipper?> GetShipperByUserIdAsync(Guid userId);
    Task<Restaurant?> GetOwnedRestaurantAsync(Guid userId);
    void RemoveUserRole(UserRole userRole);
    Task AddRestrictionAsync(UserRoleRestriction restriction);
    Task<List<UserRoleRestriction>> GetActiveRestrictionsAsync(Guid userId);
    Task<UserRoleRestriction?> GetActiveRestrictionForAppealAsync(Guid userId, string roleName);
    Task AddAppealAsync(UserRoleAppeal appeal);
    Task<List<Guid>> GetAdminUserIdsAsync();
    Task<List<AdminRoleAppealResponse>> GetPendingAppealsAsync();
    Task<UserRoleAppeal?> GetAppealForReviewAsync(Guid appealId);
    Task<bool> HasUserRoleAsync(Guid userId, Guid roleId);
    Task AddUserRoleAsync(UserRole userRole);
}
