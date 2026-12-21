using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class HouseBidResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Lost",
                table: "ads_house_stats",
                type: "NUMBER(19)",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Won",
                table: "ads_house_stats",
                type: "NUMBER(19)",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Lost",
                table: "ads_house_stats");

            migrationBuilder.DropColumn(
                name: "Won",
                table: "ads_house_stats");
        }
    }
}
