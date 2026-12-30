using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddStudioBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProfessionalId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProfessionalName",
                table: "Reservations",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServiceDurationMinutes",
                table: "Reservations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ServiceId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ServiceName",
                table: "Reservations",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ServicePrice",
                table: "Reservations",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StudioAutoConfirm",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "StudioBookingEnabled",
                table: "ParkingLots",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "StudioMinLeadMinutes",
                table: "ParkingLots",
                type: "int",
                nullable: false,
                defaultValue: 60);

            migrationBuilder.AddColumn<int>(
                name: "StudioSlotStepMinutes",
                table: "ParkingLots",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "DurationMinutes",
                table: "MenuItems",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.CreateTable(
                name: "StudioProfessionals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    PhotoUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioProfessionals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudioProfessionals_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudioProfessionalServices",
                columns: table => new
                {
                    ProfessionalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioProfessionalServices", x => new { x.ProfessionalId, x.MenuItemId });
                    table.ForeignKey(
                        name: "FK_StudioProfessionalServices_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudioProfessionalServices_StudioProfessionals_ProfessionalId",
                        column: x => x.ProfessionalId,
                        principalTable: "StudioProfessionals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudioProfessionalWorkingHours",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProfessionalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    OpensAt = table.Column<TimeOnly>(type: "time", nullable: true),
                    ClosesAt = table.Column<TimeOnly>(type: "time", nullable: true),
                    IsClosed = table.Column<bool>(type: "bit", nullable: false),
                    Is24Hours = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioProfessionalWorkingHours", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudioProfessionalWorkingHours_StudioProfessionals_ProfessionalId",
                        column: x => x.ProfessionalId,
                        principalTable: "StudioProfessionals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StudioTimeBlocks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProfessionalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudioTimeBlocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudioTimeBlocks_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StudioTimeBlocks_StudioProfessionals_ProfessionalId",
                        column: x => x.ProfessionalId,
                        principalTable: "StudioProfessionals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ProfessionalId_StartsAtUtc",
                table: "Reservations",
                columns: new[] { "ProfessionalId", "StartsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_ServiceId",
                table: "Reservations",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_StudioProfessionals_ParkingLotId_SortOrder",
                table: "StudioProfessionals",
                columns: new[] { "ParkingLotId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_StudioProfessionalServices_MenuItemId",
                table: "StudioProfessionalServices",
                column: "MenuItemId");

            migrationBuilder.CreateIndex(
                name: "IX_StudioProfessionalWorkingHours_ProfessionalId_DayOfWeek",
                table: "StudioProfessionalWorkingHours",
                columns: new[] { "ProfessionalId", "DayOfWeek" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudioTimeBlocks_ParkingLotId_StartsAtUtc",
                table: "StudioTimeBlocks",
                columns: new[] { "ParkingLotId", "StartsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_StudioTimeBlocks_ProfessionalId",
                table: "StudioTimeBlocks",
                column: "ProfessionalId");

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_MenuItems_ServiceId",
                table: "Reservations",
                column: "ServiceId",
                principalTable: "MenuItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_StudioProfessionals_ProfessionalId",
                table: "Reservations",
                column: "ProfessionalId",
                principalTable: "StudioProfessionals",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_MenuItems_ServiceId",
                table: "Reservations");

            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_StudioProfessionals_ProfessionalId",
                table: "Reservations");

            migrationBuilder.DropTable(
                name: "StudioProfessionalServices");

            migrationBuilder.DropTable(
                name: "StudioProfessionalWorkingHours");

            migrationBuilder.DropTable(
                name: "StudioTimeBlocks");

            migrationBuilder.DropTable(
                name: "StudioProfessionals");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_ProfessionalId_StartsAtUtc",
                table: "Reservations");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_ServiceId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ProfessionalId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ProfessionalName",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ServiceDurationMinutes",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ServiceId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ServiceName",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "ServicePrice",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "StudioAutoConfirm",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "StudioBookingEnabled",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "StudioMinLeadMinutes",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "StudioSlotStepMinutes",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "DurationMinutes",
                table: "MenuItems");
        }
    }
}
