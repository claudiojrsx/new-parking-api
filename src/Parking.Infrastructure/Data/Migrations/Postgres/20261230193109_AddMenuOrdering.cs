using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddMenuOrdering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MenuOrderId",
                table: "PointTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MenuOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlaceName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TableId = table.Column<Guid>(type: "uuid", nullable: true),
                    TableName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrders_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MenuOrders_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderSettings",
                columns: table => new
                {
                    ParkingLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ValidationMode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CodeExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CodeValidHours = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderSettings", x => x.ParkingLotId);
                    table.ForeignKey(
                        name: "FK_MenuOrderSettings_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderTables",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderTables", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrderTables_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderValidations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TableId = table.Column<Guid>(type: "uuid", nullable: true),
                    TableName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CredentialHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderValidations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrderValidations_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MenuOrderValidations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MenuOrderItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuOrderItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MenuOrderItems_MenuOrders_MenuOrderId",
                        column: x => x.MenuOrderId,
                        principalTable: "MenuOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_PointTransactions_EarnMenuOrder",
                table: "PointTransactions",
                column: "MenuOrderId",
                unique: true,
                filter: "\"MenuOrderId\" IS NOT NULL AND \"Type\" = 'earn'");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderItems_MenuItemId",
                table: "MenuOrderItems",
                column: "MenuItemId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderItems_MenuOrderId",
                table: "MenuOrderItems",
                column: "MenuOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrders_ParkingLotId_Status_CreatedAtUtc",
                table: "MenuOrders",
                columns: new[] { "ParkingLotId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrders_UserId_CreatedAtUtc",
                table: "MenuOrders",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrders_UserId_ParkingLotId_CreatedAtUtc",
                table: "MenuOrders",
                columns: new[] { "UserId", "ParkingLotId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderTables_ParkingLotId_CreatedAtUtc",
                table: "MenuOrderTables",
                columns: new[] { "ParkingLotId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderTables_ParkingLotId_TokenHash",
                table: "MenuOrderTables",
                columns: new[] { "ParkingLotId", "TokenHash" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderValidations_ParkingLotId",
                table: "MenuOrderValidations",
                column: "ParkingLotId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderValidations_TableId",
                table: "MenuOrderValidations",
                column: "TableId");

            migrationBuilder.CreateIndex(
                name: "IX_MenuOrderValidations_UserId_ParkingLotId_ExpiresAtUtc",
                table: "MenuOrderValidations",
                columns: new[] { "UserId", "ParkingLotId", "ExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenuOrderItems");

            migrationBuilder.DropTable(
                name: "MenuOrderSettings");

            migrationBuilder.DropTable(
                name: "MenuOrderTables");

            migrationBuilder.DropTable(
                name: "MenuOrderValidations");

            migrationBuilder.DropTable(
                name: "MenuOrders");

            migrationBuilder.DropIndex(
                name: "UX_PointTransactions_EarnMenuOrder",
                table: "PointTransactions");

            migrationBuilder.DropColumn(
                name: "MenuOrderId",
                table: "PointTransactions");
        }
    }
}
