using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class HouseStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ads_house_stats",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Day = table.Column<int>(type: "int", nullable: false),
                    CampaignId = table.Column<int>(type: "int", nullable: false),
                    CreativeId = table.Column<int>(type: "int", nullable: false),
                    Tier = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Slot = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Shown = table.Column<long>(type: "bigint", nullable: false),
                    Clicks = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_house_stats", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ads_house_stats_TenantId",
                table: "ads_house_stats",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_house_stats_TenantId_CampaignId",
                table: "ads_house_stats",
                columns: new[] { "TenantId", "CampaignId" });

            migrationBuilder.CreateIndex(
                name: "IX_ads_house_stats_TenantId_Day_CampaignId_CreativeId_Tier_Slot",
                table: "ads_house_stats",
                columns: new[] { "TenantId", "Day", "CampaignId", "CreativeId", "Tier", "Slot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ads_house_stats");
        }
    }
}
