using System.Reflection;
using FoodDelivery.Constants;
using FoodDelivery.Controllers;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Service.Implements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace FoodDelivery.Tests;

public class PermissionAuthorizationTests
{
    [Fact]
    public void NoControllerUsesHardcodedAuthorizeRoles()
    {
        var controllerTypes = typeof(OrdersController).Assembly
            .GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        var violations = new List<string>();

        foreach (var controller in controllerTypes)
        {
            var classRoles = controller.GetCustomAttributes<AuthorizeAttribute>()
                .Where(a => !string.IsNullOrWhiteSpace(a.Roles));
            foreach (var attr in classRoles)
                violations.Add($"{controller.Name} has [Authorize(Roles = \"{attr.Roles}\")]");

            foreach (var method in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                var methodRoles = method.GetCustomAttributes<AuthorizeAttribute>()
                    .Where(a => !string.IsNullOrWhiteSpace(a.Roles));
                foreach (var attr in methodRoles)
                    violations.Add($"{controller.Name}.{method.Name} has [Authorize(Roles = \"{attr.Roles}\")]");
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public async Task EveryHasPermissionPolicyUsedInControllersIsSeededInDatabase()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var seededPermissions = (await context.Permissions
            .AsNoTracking()
            .Select(p => p.Name)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var controllerTypes = typeof(OrdersController).Assembly
            .GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        var missing = new List<string>();

        foreach (var controller in controllerTypes)
        {
            foreach (var attr in controller.GetCustomAttributes<HasPermissionAttribute>())
            {
                if (!string.IsNullOrWhiteSpace(attr.Policy) && !seededPermissions.Contains(attr.Policy))
                    missing.Add($"{controller.Name}: {attr.Policy}");
            }

            foreach (var method in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                foreach (var attr in method.GetCustomAttributes<HasPermissionAttribute>())
                {
                    if (!string.IsNullOrWhiteSpace(attr.Policy) && !seededPermissions.Contains(attr.Policy))
                        missing.Add($"{controller.Name}.{method.Name}: {attr.Policy}");
                }
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public async Task PermissionServiceEvaluatesSeededPermissionsAndInvalidatesCacheOnRoleChange()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = "Customer Turning Shipper",
            Email = "perm-test@example.com",
            Phone = "0905123456",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        context.Users.Add(user);
        context.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = RoleIds.Customer });
        await context.SaveChangesAsync();

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var service = new PermissionService(new UserRepository(context), memoryCache);

        // Customer has Chat, Wallet, Notifications, Restaurant.Apply, Voucher.Apply — but NOT Shipper.UpdateLocation
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Chat.Send));
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Wallet.View));
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Notifications.View));
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Restaurants.Apply));
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Vouchers.Apply));
        Assert.False(await service.HasPermissionAsync(user.Id, Permissions.Shippers.UpdateLocation));
        Assert.False(await service.HasPermissionAsync(user.Id, Permissions.Vouchers.ManagePlatform));

        // Grant Shipper role in DB
        context.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = RoleIds.Shipper });
        await context.SaveChangesAsync();

        // Still cached until invalidated
        Assert.False(await service.HasPermissionAsync(user.Id, Permissions.Shippers.UpdateLocation));

        // After invalidation, new permission is immediately active
        await service.InvalidateCacheAsync(user.Id);
        Assert.True(await service.HasPermissionAsync(user.Id, Permissions.Shippers.UpdateLocation));
    }
}
