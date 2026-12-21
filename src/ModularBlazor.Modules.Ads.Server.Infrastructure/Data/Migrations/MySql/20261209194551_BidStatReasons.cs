using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class BidStatReasons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Raw SQL: the MySQL provider writes DropIndex without quoting the name, and this name ends in "~" (EF shortened it
            // to MySQL's 64 characters), which is a syntax error.
            migrationBuilder.Sql("DROP INDEX `IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome~` ON `ads_bid_stats`;");

            migrationBuilder.AddColumn<string>(
                name: "DealId",
                table: "ads_bid_stats",
                type: "varchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "ads_bid_stats",
                type: "varchar(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome~",
                table: "ads_bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket", "Reason", "DealId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Raw SQL: the MySQL provider writes DropIndex without quoting the name, and this name ends in "~" (EF shortened it
            // to MySQL's 64 characters), which is a syntax error.
            migrationBuilder.Sql("DROP INDEX `IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome~` ON `ads_bid_stats`;");

            migrationBuilder.DropColumn(
                name: "DealId",
                table: "ads_bid_stats");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "ads_bid_stats");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome~",
                table: "ads_bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket" },
                unique: true);
        }
    }
}
