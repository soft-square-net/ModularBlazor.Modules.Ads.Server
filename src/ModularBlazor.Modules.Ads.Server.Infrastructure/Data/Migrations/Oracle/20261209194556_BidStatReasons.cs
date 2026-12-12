using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class BidStatReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket",
                table: "ads_bid_stats");

            migrationBuilder.AddColumn<string>(
                name: "DealId",
                table: "ads_bid_stats",
                type: "NVARCHAR2(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "ads_bid_stats",
                type: "NVARCHAR2(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket_Reason_DealId",
                table: "ads_bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket", "Reason", "DealId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket_Reason_DealId",
                table: "ads_bid_stats");

            migrationBuilder.DropColumn(
                name: "DealId",
                table: "ads_bid_stats");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "ads_bid_stats");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket",
                table: "ads_bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket" },
                unique: true);
        }
    }
}
