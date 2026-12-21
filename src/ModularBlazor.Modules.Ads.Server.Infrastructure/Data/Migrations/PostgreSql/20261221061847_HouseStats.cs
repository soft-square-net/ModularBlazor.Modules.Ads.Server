using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class HouseStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "house_stats",
                schema: "ads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Day = table.Column<int>(type: "integer", nullable: false),
                    CampaignId = table.Column<int>(type: "integer", nullable: false),
                    CreativeId = table.Column<int>(type: "integer", nullable: false),
                    Tier = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Slot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Shown = table.Column<long>(type: "bigint", nullable: false),
                    Clicks = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_house_stats", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_house_stats_TenantId",
                schema: "ads",
                table: "house_stats",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_house_stats_TenantId_CampaignId",
                schema: "ads",
                table: "house_stats",
                columns: new[] { "TenantId", "CampaignId" });

            migrationBuilder.CreateIndex(
                name: "IX_house_stats_TenantId_Day_CampaignId_CreativeId_Tier_Slot",
                schema: "ads",
                table: "house_stats",
                columns: new[] { "TenantId", "Day", "CampaignId", "CreativeId", "Tier", "Slot" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "house_stats",
                schema: "ads");
        }
    }
}
