using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FoodDelivery.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveTrackingAndAutomationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "CurrentLatitude",
                table: "Shippers",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "CurrentLongitude",
                table: "Shippers",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastLocationUpdatedAt",
                table: "Shippers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ShippingLatitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ShippingLongitude",
                table: "Orders",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderDetails_DispatchStatus_DispatchStartedAt",
                table: "OrderDetails",
                columns: new[] { "DispatchStatus", "DispatchStartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDetails_Status_PaymentMethod_PaymentStatus",
                table: "OrderDetails",
                columns: new[] { "Status", "PaymentMethod", "PaymentStatus" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderDetails_DispatchStatus_DispatchStartedAt",
                table: "OrderDetails");

            migrationBuilder.DropIndex(
                name: "IX_OrderDetails_Status_PaymentMethod_PaymentStatus",
                table: "OrderDetails");

            migrationBuilder.DropColumn(
                name: "CurrentLatitude",
                table: "Shippers");

            migrationBuilder.DropColumn(
                name: "CurrentLongitude",
                table: "Shippers");

            migrationBuilder.DropColumn(
                name: "LastLocationUpdatedAt",
                table: "Shippers");

            migrationBuilder.DropColumn(
                name: "ShippingLatitude",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ShippingLongitude",
                table: "Orders");
        }
    }
}
