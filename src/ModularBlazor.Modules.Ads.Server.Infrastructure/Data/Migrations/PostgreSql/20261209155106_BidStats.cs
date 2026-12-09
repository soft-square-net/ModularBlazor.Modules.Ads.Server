using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class BidStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bid_stats",
                schema: "ads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Day = table.Column<int>(type: "integer", nullable: false),
                    Tier = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Bidder = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SlotType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Size = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    CpmBucket = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    Events = table.Column<long>(type: "bigint", nullable: false),
                    Estimated = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bid_stats", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bid_stats_TenantId",
                schema: "ads",
                table: "bid_stats",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_bid_stats_TenantId_Day_Tier_Bidder_SlotType_Size_Outcome_Cp~",
                schema: "ads",
                table: "bid_stats",
                columns: new[] { "TenantId", "Day", "Tier", "Bidder", "SlotType", "Size", "Outcome", "CpmBucket" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bid_stats",
                schema: "ads");
        }
    }
}
