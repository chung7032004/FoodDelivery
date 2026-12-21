using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FoodDelivery.Migrations
{
    /// <inheritdoc />
    public partial class AddDispatchOfferAndRejections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OfferExpiresAt",
                table: "OrderDetails",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OfferedToShipperId",
                table: "OrderDetails",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderDispatchRejections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipperId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsTimeout = table.Column<bool>(type: "boolean", nullable: false),
                    RejectedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderDispatchRejections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderDispatchRejections_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrderDispatchRejections_Shippers_ShipperId",
                        column: x => x.ShipperId,
                        principalTable: "Shippers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDetails_OfferedToShipperId_OfferExpiresAt",
                table: "OrderDetails",
                columns: new[] { "OfferedToShipperId", "OfferExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDispatchRejections_OrderId_ShipperId",
                table: "OrderDispatchRejections",
                columns: new[] { "OrderId", "ShipperId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderDispatchRejections_ShipperId",
                table: "OrderDispatchRejections",
                column: "ShipperId");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderDetails_Shippers_OfferedToShipperId",
                table: "OrderDetails",
                column: "OfferedToShipperId",
                principalTable: "Shippers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderDetails_Shippers_OfferedToShipperId",
                table: "OrderDetails");

            migrationBuilder.DropTable(
                name: "OrderDispatchRejections");

            migrationBuilder.DropIndex(
                name: "IX_OrderDetails_OfferedToShipperId_OfferExpiresAt",
                table: "OrderDetails");

            migrationBuilder.DropColumn(
                name: "OfferExpiresAt",
                table: "OrderDetails");

            migrationBuilder.DropColumn(
                name: "OfferedToShipperId",
                table: "OrderDetails");
        }
    }
}
