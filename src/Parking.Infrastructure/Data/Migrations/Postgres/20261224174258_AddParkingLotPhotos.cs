using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddParkingLotPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ParkingLotPhotos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParkingLotPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParkingLotPhotos_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ParkingLotPhotos_ParkingLotId_SortOrder",
                table: "ParkingLotPhotos",
                columns: new[] { "ParkingLotId", "SortOrder" });

            // Capa legada vira a primeira foto da galeria: quem já tinha
            // PhotoUrl (upload da etapa "foto de capa") não perde nada —
            // o arquivo continua onde está e o registro nasce com
            // SortOrder 0. PhotoUrl segue sincronizado com a capa.
            migrationBuilder.Sql(
                """
                INSERT INTO "ParkingLotPhotos" ("Id", "ParkingLotId", "Url", "SortOrder", "CreatedAtUtc")
                SELECT gen_random_uuid(), "Id", "PhotoUrl", 0, CURRENT_TIMESTAMP
                FROM "ParkingLots"
                WHERE "PhotoUrl" IS NOT NULL AND "PhotoUrl" <> '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParkingLotPhotos");
        }
    }
}
