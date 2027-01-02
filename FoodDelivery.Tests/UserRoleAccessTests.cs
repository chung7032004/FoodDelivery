using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Account;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class UserRoleAccessTests
{
    [Fact]
    public async Task ApprovedRestaurantWithoutRole_ExposesAppealAndRestoresRoleWhenAdminApproves()
    {
        await using var db = await RoleAccessDatabase.CreateAsync(assignRestaurantOwnerRole: false);
        var service = db.CreateService();

        // 1. User has Approved restaurant, NO RestaurantOwner role, NO prior restriction record -> still sees appealable entry.
        var initialRestrictions = await service.GetMyRestrictionsAsync(db.OwnerId);
        Assert.True(initialRestrictions.IsSuccess);
        var entry = Assert.Single(initialRestrictions.Data!);
        Assert.Equal("RestaurantOwner", entry.RoleName);
        Assert.Null(entry.AppealStatus);

        // 2. User submits appeal -> backend creates restriction + pending appeal automatically.
        var submitResult = await service.SubmitAppealAsync(db.OwnerId, new SubmitRoleAppealRequest
        {
            RoleName = "RestaurantOwner",
            Reason = "Quán của tôi đã được duyệt nhưng tài khoản bị mất quyền Chủ nhà hàng."
        });
        Assert.True(submitResult.IsSuccess);

        var pendingAppeals = await service.GetPendingAppealsAsync();
        Assert.True(pendingAppeals.IsSuccess);
        var appeal = Assert.Single(pendingAppeals.Data!);
        Assert.Equal("RestaurantOwner", appeal.RoleName);

        // 3. Admin approves appeal -> RestaurantOwner role is restored and restriction closed.
        var reviewResult = await service.ReviewAppealAsync(appeal.AppealId, db.AdminId, new ReviewRoleAppealRequest
        {
            IsApproved = true,
            Response = "Đã xác minh và khôi phục quyền chủ nhà hàng."
        });
        Assert.True(reviewResult.IsSuccess);

        Assert.True(await db.Context.UserRoles.AnyAsync(ur =>
            ur.UserId == db.OwnerId && ur.RoleId == RoleIds.RestaurantOwner));

        var afterApprovalRestrictions = await service.GetMyRestrictionsAsync(db.OwnerId);
        Assert.True(afterApprovalRestrictions.IsSuccess);
        Assert.Empty(afterApprovalRestrictions.Data!);
    }

    [Fact]
    public async Task ApprovedRestaurantWithRole_ReturnsNoRestrictions()
    {
        await using var db = await RoleAccessDatabase.CreateAsync(assignRestaurantOwnerRole: true);
        var service = db.CreateService();

        var restrictions = await service.GetMyRestrictionsAsync(db.OwnerId);
        Assert.True(restrictions.IsSuccess);
        Assert.Empty(restrictions.Data!);
    }

    private sealed class RoleAccessDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private RoleAccessDatabase(
            SqliteConnection connection,
            FoodContext context,
            Guid adminId,
            Guid ownerId)
        {
            _connection = connection;
            Context = context;
            AdminId = adminId;
            OwnerId = ownerId;
        }

        public FoodContext Context { get; }
        public Guid AdminId { get; }
        public Guid OwnerId { get; }

        public UserRoleAccessService CreateService()
        {
            var notification = new Mock<INotificationService>();
            notification
                .Setup(n => n.CreateNotificationAsync(It.IsAny<Guid>(), It.IsAny<NotificationRequest>()))
                .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));

            return new UserRoleAccessService(
                new UserRoleAccessRepository(Context),
                new UnitOfWork(Context),
                notification.Object);
        }

        public static async Task<RoleAccessDatabase> CreateAsync(bool assignRestaurantOwnerRole)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var admin = new User
            {
                FullName = "Admin",
                Email = $"admin-{Guid.NewGuid():N}@test.local",
                Phone = "0901111111"
            };
            var owner = new User
            {
                FullName = "Restaurant Owner",
                Email = $"owner-{Guid.NewGuid():N}@test.local",
                Phone = "0902222222"
            };
            context.Users.AddRange(admin, owner);
            context.UserRoles.Add(new UserRole { User = admin, RoleId = RoleIds.Admin });
            context.UserRoles.Add(new UserRole { User = owner, RoleId = RoleIds.Customer });
            if (assignRestaurantOwnerRole)
            {
                context.UserRoles.Add(new UserRole { User = owner, RoleId = RoleIds.RestaurantOwner });
            }

            context.Restaurants.Add(new Restaurant
            {
                Owner = owner,
                Name = "Quán Test",
                Address = "123 Lê Lợi",
                Phone = "0903333333",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = false,
                ReviewedByAdminId = admin.Id,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
            return new RoleAccessDatabase(connection, context, admin.Id, owner.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
