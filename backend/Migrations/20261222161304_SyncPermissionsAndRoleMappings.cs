using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace FoodDelivery.Migrations
{
    /// <inheritdoc />
    public partial class SyncPermissionsAndRoleMappings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Id", "CreatedAt", "Description", "Name", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("073c61a6-b365-a417-6f04-364d7cab4092"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Vouchers - ManagePlatform", "Permissions.Vouchers.ManagePlatform", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Vouchers - Apply", "Permissions.Vouchers.Apply", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Shippers - UpdateLocation", "Permissions.Shippers.UpdateLocation", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Vouchers - ViewRestaurant", "Permissions.Vouchers.ViewRestaurant", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("142e0285-f45c-82e6-a240-07fa79eaef23"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Restaurants - ReviewApplications", "Permissions.Restaurants.ReviewApplications", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Chat - Send", "Permissions.Chat.Send", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Chat - View", "Permissions.Chat.View", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Wallet - View", "Permissions.Wallet.View", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Vouchers - ManageRestaurant", "Permissions.Vouchers.ManageRestaurant", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Orders - RetryDispatch", "Permissions.Orders.RetryDispatch", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("a1cbf5b1-5837-3bd0-8dc7-fe4106f4106b"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Restaurants - ViewApplications", "Permissions.Restaurants.ViewApplications", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Restaurants - Apply", "Permissions.Restaurants.Apply", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("d0748024-fa14-011d-6fa6-97f8f65c52e6"), new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Quyền cho Orders - CancelByAdmin", "Permissions.Orders.CancelByAdmin", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.InsertData(
                table: "RolePermissions",
                columns: new[] { "PermissionId", "RoleId" },
                values: new object[,]
                {
                    { new Guid("1b25fc03-7ad1-c69c-dae0-25daab39a24b"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("db454c1f-a726-589d-5585-7ee8c79c3434"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("0798cb38-d699-bcc8-774f-87ac16dcb56d"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("1b25fc03-7ad1-c69c-dae0-25daab39a24b"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("745be01f-d2c8-8cca-6684-f322171229ff"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("d8d648d0-c0f5-523a-3dda-d95613982d96"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("979367dc-0890-f8d6-dbf6-b999ac3b0b0d"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("073c61a6-b365-a417-6f04-364d7cab4092"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("142e0285-f45c-82e6-a240-07fa79eaef23"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("a1cbf5b1-5837-3bd0-8dc7-fe4106f4106b"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("d0748024-fa14-011d-6fa6-97f8f65c52e6"), new Guid("11111111-1111-1111-1111-111111111111") },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("22222222-2222-2222-2222-222222222222") },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("33333333-3333-3333-3333-333333333333") },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("44444444-4444-4444-4444-444444444444") },
                    { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("55555555-5555-5555-5555-555555555555") },
                    { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("55555555-5555-5555-5555-555555555555") }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("073c61a6-b365-a417-6f04-364d7cab4092"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("142e0285-f45c-82e6-a240-07fa79eaef23"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a1cbf5b1-5837-3bd0-8dc7-fe4106f4106b"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("d0748024-fa14-011d-6fa6-97f8f65c52e6"), new Guid("11111111-1111-1111-1111-111111111111") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("1b25fc03-7ad1-c69c-dae0-25daab39a24b"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("db454c1f-a726-589d-5585-7ee8c79c3434"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("22222222-2222-2222-2222-222222222222") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("0798cb38-d699-bcc8-774f-87ac16dcb56d"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("1b25fc03-7ad1-c69c-dae0-25daab39a24b"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("745be01f-d2c8-8cca-6684-f322171229ff"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("d8d648d0-c0f5-523a-3dda-d95613982d96"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("33333333-3333-3333-3333-333333333333") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("979367dc-0890-f8d6-dbf6-b999ac3b0b0d"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("44444444-4444-4444-4444-444444444444") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("2186640f-916d-02d0-501e-e4b1fa472591"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("5273f960-e88a-b69b-c87c-aa16332b9d5d"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("924c4e8c-1963-ec6b-7602-4a7700971a14"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "RolePermissions",
                keyColumns: new[] { "PermissionId", "RoleId" },
                keyValues: new object[] { new Guid("ee00f29c-4500-640d-cb1d-8909ae281747"), new Guid("55555555-5555-5555-5555-555555555555") });

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("073c61a6-b365-a417-6f04-364d7cab4092"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("095a42ff-cfd7-6384-b3c7-f5543ffcfcfc"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("0aefa4d0-de1d-0903-8b5d-95d0e63635dc"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("133960fe-621b-ffdf-c9ab-60f22e993c34"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("142e0285-f45c-82e6-a240-07fa79eaef23"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("16903ea9-34cc-fc4e-d906-c81150eab04b"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("16d36f44-a5a6-c00b-4359-5064850ddfdd"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("2186640f-916d-02d0-501e-e4b1fa472591"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("4704a4e6-90b0-a88b-9ff2-cfacc8af6130"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("950179b9-9a0e-ef4d-7e56-be76eb4a4c13"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("a1cbf5b1-5837-3bd0-8dc7-fe4106f4106b"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("a630c8f4-0966-fb44-d9c5-0aff2ea66cca"));

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: new Guid("d0748024-fa14-011d-6fa6-97f8f65c52e6"));
        }
    }
}
