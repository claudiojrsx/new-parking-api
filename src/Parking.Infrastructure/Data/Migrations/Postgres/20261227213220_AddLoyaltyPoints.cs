using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddLoyaltyPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NotifyPoints",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "PointsBalance",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsCost",
                table: "CouponCampaigns",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PointTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PlaceId = table.Column<Guid>(type: "uuid", nullable: true),
                    PlaceName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    CampaignId = table.Column<Guid>(type: "uuid", nullable: true),
                    CouponClaimId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointTransactions_CouponClaims_CouponClaimId",
                        column: x => x.CouponClaimId,
                        principalTable: "CouponClaims",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PointTransactions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_PointsBalance_NonNegative",
                table: "Users",
                sql: "\"PointsBalance\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_CouponCampaigns_PointsCost_IsActive_EndsAtUtc",
                table: "CouponCampaigns",
                columns: new[] { "PointsCost", "IsActive", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PointTransactions_CampaignId_Type",
                table: "PointTransactions",
                columns: new[] { "CampaignId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_PointTransactions_UserId_CreatedAtUtc",
                table: "PointTransactions",
                columns: new[] { "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_PointTransactions_EarnClaim",
                table: "PointTransactions",
                column: "CouponClaimId",
                unique: true,
                filter: "\"CouponClaimId\" IS NOT NULL AND \"Type\" = 'earn'");

            migrationBuilder.CreateIndex(
                name: "UX_PointTransactions_SpendClaim",
                table: "PointTransactions",
                column: "CouponClaimId",
                unique: true,
                filter: "\"CouponClaimId\" IS NOT NULL AND \"Type\" = 'spend'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PointTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_PointsBalance_NonNegative",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_CouponCampaigns_PointsCost_IsActive_EndsAtUtc",
                table: "CouponCampaigns");

            migrationBuilder.DropColumn(
                name: "NotifyPoints",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PointsBalance",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PointsCost",
                table: "CouponCampaigns");
        }
    }
}
