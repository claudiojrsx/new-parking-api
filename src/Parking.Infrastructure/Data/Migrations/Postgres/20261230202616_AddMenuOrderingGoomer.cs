using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddMenuOrderingGoomer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PixKey",
                table: "MenuOrderSettings",
                type: "character varying(77)",
                maxLength: 77,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixMode",
                table: "MenuOrderSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "off");

            migrationBuilder.AddColumn<string>(
                name: "PixReceiverCity",
                table: "MenuOrderSettings",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixReceiverName",
                table: "MenuOrderSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "MenuOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "payAtPlace");

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "MenuOrders",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unpaid");

            migrationBuilder.AddColumn<decimal>(
                name: "PixAmount",
                table: "MenuOrders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixKey",
                table: "MenuOrders",
                type: "character varying(77)",
                maxLength: 77,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixReceiverCity",
                table: "MenuOrders",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixReceiverName",
                table: "MenuOrders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PixTxId",
                table: "MenuOrders",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SplitPeople",
                table: "MenuOrders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StockSettled",
                table: "MenuOrders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "StockDecremented",
                table: "MenuOrderItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "StockQuantity",
                table: "MenuItems",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MenuItemOptionGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    MinSelections = table.Column<int>(type: "integer", nullable: false),
                    MaxSelections = table.Column<int>(type: "integer", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemOptionGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuItemOptionGroups_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderItemOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuOrderItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemOptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    OptionName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    PriceDelta = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderItemOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrderItemOptions_MenuOrderItems_MenuOrderItemId",
                        column: x => x.MenuOrderItemId,
                        principalTable: "MenuOrderItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderSplitParts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    PaymentStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    PixKey = table.Column<string>(type: "character varying(77)", maxLength: 77, nullable: true),
                    PixReceiverName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PixReceiverCity = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PixTxId = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderSplitParts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrderSplitParts_MenuOrders_MenuOrderId",
                        column: x => x.MenuOrderId,
                        principalTable: "MenuOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuItemOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    PriceDelta = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    IsAvailable = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuItemOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuItemOptions_MenuItemOptionGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "MenuItemOptionGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemOptionGroups_MenuItemId_SortOrder",
                table: "MenuItemOptionGroups",
                columns: new[] { "MenuItemId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemOptions_GroupId_SortOrder",
                table: "MenuItemOptions",
                columns: new[] { "GroupId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderItemOptions_MenuOrderItemId",
                table: "MenuOrderItemOptions",
                column: "MenuOrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderSplitParts_MenuOrderId_Index",
                table: "MenuOrderSplitParts",
                columns: new[] { "MenuOrderId", "Index" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenuItemOptions");

            migrationBuilder.DropTable(
                name: "MenuOrderItemOptions");

            migrationBuilder.DropTable(
                name: "MenuOrderSplitParts");

            migrationBuilder.DropTable(
                name: "MenuItemOptionGroups");

            migrationBuilder.DropColumn(
                name: "PixKey",
                table: "MenuOrderSettings");

            migrationBuilder.DropColumn(
                name: "PixMode",
                table: "MenuOrderSettings");

            migrationBuilder.DropColumn(
                name: "PixReceiverCity",
                table: "MenuOrderSettings");

            migrationBuilder.DropColumn(
                name: "PixReceiverName",
                table: "MenuOrderSettings");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PixAmount",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PixKey",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PixReceiverCity",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PixReceiverName",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "PixTxId",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "SplitPeople",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "StockSettled",
                table: "MenuOrders");

            migrationBuilder.DropColumn(
                name: "StockDecremented",
                table: "MenuOrderItems");

            migrationBuilder.DropColumn(
                name: "StockQuantity",
                table: "MenuItems");
        }
    }
}
