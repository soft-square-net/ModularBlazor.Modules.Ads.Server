using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.Oracle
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
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Day = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    CampaignId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    CreativeId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Tier = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    Slot = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    Shown = table.Column<long>(type: "NUMBER(19)", nullable: false),
                    Clicks = table.Column<long>(type: "NUMBER(19)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_house_stats", x => x.Id);
                });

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
