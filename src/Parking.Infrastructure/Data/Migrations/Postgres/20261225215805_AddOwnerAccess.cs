using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddOwnerAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OwnerAccessStatus",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "none");

            migrationBuilder.AddColumn<string>(
                name: "OwnerRejectionReason",
                table: "Users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerRequestCity",
                table: "Users",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerRequestEstablishmentName",
                table: "Users",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerRequestPhone",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerRequestPlaceType",
                table: "Users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerRequestedAtUtc",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerReviewedAtUtc",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_OwnerAccessStatus",
                table: "Users",
                column: "OwnerAccessStatus");

            // Grandfather: quem já tinha local cadastrado antes desta
            // etapa continua podendo cadastrar (approved), sem precisar
            // solicitar. Idempotente: rodar de novo não muda quem já
            // está approved.
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"OwnerAccessStatus\" = 'approved' " +
                "WHERE \"OwnerAccessStatus\" <> 'approved' AND EXISTS (" +
                "SELECT 1 FROM \"ParkingLots\" " +
                "WHERE \"ParkingLots\".\"OwnerId\" = \"Users\".\"Id\");");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_OwnerAccessStatus",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerAccessStatus",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRejectionReason",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRequestCity",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRequestEstablishmentName",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRequestPhone",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRequestPlaceType",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerRequestedAtUtc",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "OwnerReviewedAtUtc",
                table: "Users");
        }
    }
}
