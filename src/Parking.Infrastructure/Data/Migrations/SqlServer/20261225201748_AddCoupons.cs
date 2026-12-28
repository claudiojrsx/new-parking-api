using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parking.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddCoupons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CouponCampaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsageLimit = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponCampaigns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CouponCampaigns_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CouponClaims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(14)", maxLength: 14, nullable: false),
                    DeviceTokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ClaimedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RedeemedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CouponClaims_CouponCampaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "CouponCampaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CouponClaims_ParkingLots_ParkingLotId",
                        column: x => x.ParkingLotId,
                        principalTable: "ParkingLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CouponCampaigns_ParkingLotId_IsActive_EndsAtUtc",
                table: "CouponCampaigns",
                columns: new[] { "ParkingLotId", "IsActive", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponClaims_CampaignId_DeviceTokenHash",
                table: "CouponClaims",
                columns: new[] { "CampaignId", "DeviceTokenHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CouponClaims_CampaignId_RedeemedAtUtc",
                table: "CouponClaims",
                columns: new[] { "CampaignId", "RedeemedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponClaims_Code",
                table: "CouponClaims",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CouponClaims_ParkingLotId",
                table: "CouponClaims",
                column: "ParkingLotId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CouponClaims");

            migrationBuilder.DropTable(
                name: "CouponCampaigns");
        }
    }
}
