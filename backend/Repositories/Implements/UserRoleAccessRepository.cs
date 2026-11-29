using FoodDelivery.DTOs.Account;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements;

public sealed class UserRoleAccessRepository : IUserRoleAccessRepository
{
    private readonly FoodContext _context;

    public UserRoleAccessRepository(FoodContext context)
    {
        _context = context;
    }

    public Task<User?> GetUserWithRolesAsync(Guid userId) =>
        _context.Users
            .Include(user => user.UserRoles)
            .FirstOrDefaultAsync(user => user.Id == userId);

    public Task<Role?> GetRoleByNameAsync(string roleName) =>
        _context.Roles.FirstOrDefaultAsync(role => role.Name == roleName);

    public Task<bool> HasActiveRestrictionAsync(Guid userId, Guid roleId) =>
        _context.UserRoleRestrictions.AnyAsync(restriction =>
            restriction.UserId == userId && restriction.RoleId == roleId && restriction.IsActive);

    public Task<Shipper?> GetShipperByUserIdAsync(Guid userId) =>
        _context.Shippers.FirstOrDefaultAsync(shipper => shipper.UserId == userId);

    public Task<Restaurant?> GetOwnedRestaurantAsync(Guid userId) =>
        _context.Restaurants.FirstOrDefaultAsync(restaurant => restaurant.OwnerId == userId);

    public void RemoveUserRole(UserRole userRole) => _context.UserRoles.Remove(userRole);

    public Task AddRestrictionAsync(UserRoleRestriction restriction) =>
        _context.UserRoleRestrictions.AddAsync(restriction).AsTask();

    public Task<List<UserRoleRestriction>> GetActiveRestrictionsAsync(Guid userId) =>
        _context.UserRoleRestrictions
            .AsNoTracking()
            .Include(restriction => restriction.Role)
            .Include(restriction => restriction.Appeals)
            .Where(restriction => restriction.UserId == userId && restriction.IsActive)
            .OrderByDescending(restriction => restriction.RestrictedAt)
            .ToListAsync();

    public Task<UserRoleRestriction?> GetActiveRestrictionForAppealAsync(Guid userId, string roleName) =>
        _context.UserRoleRestrictions
            .Include(restriction => restriction.Role)
            .Include(restriction => restriction.Appeals)
            .FirstOrDefaultAsync(restriction =>
                restriction.UserId == userId
                && restriction.IsActive
                && restriction.Role.Name == roleName);

    public Task AddAppealAsync(UserRoleAppeal appeal) =>
        _context.UserRoleAppeals.AddAsync(appeal).AsTask();

    public Task<List<Guid>> GetAdminUserIdsAsync() =>
        _context.Users
            .Where(user => user.UserRoles.Any(userRole => userRole.Role.Name == "Admin"))
            .Select(user => user.Id)
            .ToListAsync();

    public Task<List<AdminRoleAppealResponse>> GetPendingAppealsAsync() =>
        _context.UserRoleAppeals
            .AsNoTracking()
            .Include(appeal => appeal.Restriction)
                .ThenInclude(restriction => restriction.Role)
            .Include(appeal => appeal.Restriction.User)
            .Where(appeal => appeal.Status == RoleAppealStatus.Pending && appeal.Restriction.IsActive)
            .OrderBy(appeal => appeal.SubmittedAt)
            .Select(appeal => new AdminRoleAppealResponse
            {
                AppealId = appeal.Id,
                UserId = appeal.Restriction.UserId,
                UserName = appeal.Restriction.User.FullName,
                UserEmail = appeal.Restriction.User.Email,
                RoleName = appeal.Restriction.Role.Name,
                RestrictionReason = appeal.Restriction.Reason,
                AppealReason = appeal.Reason,
                SubmittedAt = appeal.SubmittedAt
            })
            .ToListAsync();

    public Task<UserRoleAppeal?> GetAppealForReviewAsync(Guid appealId) =>
        _context.UserRoleAppeals
            .Include(appeal => appeal.Restriction)
                .ThenInclude(restriction => restriction.Role)
            .FirstOrDefaultAsync(appeal => appeal.Id == appealId);

    public Task<bool> HasUserRoleAsync(Guid userId, Guid roleId) =>
        _context.UserRoles.AnyAsync(userRole => userRole.UserId == userId && userRole.RoleId == roleId);

    public Task AddUserRoleAsync(UserRole userRole) =>
        _context.UserRoles.AddAsync(userRole).AsTask();
}
