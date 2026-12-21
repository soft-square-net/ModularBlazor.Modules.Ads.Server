using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class HouseBidResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Lost",
                schema: "ads",
                table: "house_stats",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Won",
                schema: "ads",
                table: "house_stats",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Lost",
                schema: "ads",
                table: "house_stats");

            migrationBuilder.DropColumn(
                name: "Won",
                schema: "ads",
                table: "house_stats");
        }
    }
}
