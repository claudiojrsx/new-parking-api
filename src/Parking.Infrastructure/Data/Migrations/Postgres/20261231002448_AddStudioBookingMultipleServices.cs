using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddStudioBookingMultipleServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ServiceName",
                table: "Reservations",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldMaxLength: 80,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "ReservationServices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservationId = table.Column<Guid>(type: "uuid", nullable: false),
                    MenuItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    ServiceName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationServices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReservationServices_MenuItems_MenuItemId",
                        column: x => x.MenuItemId,
                        principalTable: "MenuItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ReservationServices_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Backfill: agendamento antigo (um serviço) ganha seu item
            // a partir do snapshot legado da reserva. Idempotente.
            migrationBuilder.Sql(
                """
                INSERT INTO "ReservationServices"
                    ("Id", "ReservationId", "MenuItemId", "ServiceName",
                     "DurationMinutes", "Price", "SortOrder")
                SELECT gen_random_uuid(), r."Id", r."ServiceId",
                       r."ServiceName",
                       COALESCE(r."ServiceDurationMinutes", 30),
                       COALESCE(r."ServicePrice", 0), 0
                FROM "Reservations" r
                WHERE r."ServiceName" IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM "ReservationServices" item
                      WHERE item."ReservationId" = r."Id");
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationServices_MenuItemId",
                table: "ReservationServices",
                column: "MenuItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationServices_ReservationId_SortOrder",
                table: "ReservationServices",
                columns: new[] { "ReservationId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReservationServices");

            migrationBuilder.AlterColumn<string>(
                name: "ServiceName",
                table: "Reservations",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);
        }
    }
}
