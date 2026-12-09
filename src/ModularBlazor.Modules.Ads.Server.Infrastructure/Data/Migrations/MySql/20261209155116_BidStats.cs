using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class BidStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ads_bid_stats",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Day = table.Column<int>(type: "int", nullable: false),
                    Tier = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Bidder = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    SlotType = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Size = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Outcome = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    CpmBucket = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                    Events = table.Column<long>(type: "bigint", nullable: false),
                    Estimated = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_bid_stats", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId",
                table: "ads_bid_stats",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome~",
                table: "ads_bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ads_bid_stats");
        }
    }
}
