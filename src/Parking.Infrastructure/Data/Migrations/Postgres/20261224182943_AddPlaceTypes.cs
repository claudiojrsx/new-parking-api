using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddPlaceTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "ParkingLots",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LiveStatus",
                table: "ParkingLots",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddColumn<DateTime>(
                name: "LiveStatusUpdatedAt",
                table: "ParkingLots",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceLevel",
                table: "ParkingLots",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                table: "ParkingLots",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValueSql: "'[]'");

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "ParkingLots",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "parking");

            migrationBuilder.CreateIndex(
                name: "IX_ParkingLots_Type",
                table: "ParkingLots",
                column: "Type");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParkingLots_Type",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "LiveStatus",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "LiveStatusUpdatedAt",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "PriceLevel",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "ParkingLots");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "ParkingLots");
        }
    }
}
