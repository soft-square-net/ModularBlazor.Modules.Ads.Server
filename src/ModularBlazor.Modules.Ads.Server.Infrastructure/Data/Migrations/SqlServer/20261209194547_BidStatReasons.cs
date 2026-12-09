using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class BidStatReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket",
                schema: "ads",
                table: "bid_stats");

            migrationBuilder.AddColumn<string>(
                name: "DealId",
                schema: "ads",
                table: "bid_stats",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "ads",
                table: "bid_stats",
                type: "nvarchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket_Reason_DealId",
                schema: "ads",
                table: "bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket", "Reason", "DealId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket_Reason_DealId",
                schema: "ads",
                table: "bid_stats");

            migrationBuilder.DropColumn(
                name: "DealId",
                schema: "ads",
                table: "bid_stats");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "ads",
                table: "bid_stats");

            migrationBuilder.CreateIndex(
                name: "IX_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_CpmBucket",
                schema: "ads",
                table: "bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket" },
                unique: true);
        }
    }
}
