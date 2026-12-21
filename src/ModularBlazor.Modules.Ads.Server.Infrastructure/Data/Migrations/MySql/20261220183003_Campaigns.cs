using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Campaigns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ads_advertisers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    ContactName = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: true),
                    ContactEmail = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: true),
                    ContactPhone = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    Status = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_advertisers", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_booking_ledgers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_booking_ledgers", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_changes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    EntityId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Document = table.Column<string>(type: "longtext", maxLength: 100000, nullable: false),
                    By = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    At = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_changes", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_campaigns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    AdvertiserId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Pricing = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Status = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    FromDay = table.Column<int>(type: "int", nullable: false),
                    ToDay = table.Column<int>(type: "int", nullable: false),
                    FlatPrice = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: true),
                    FlatCurrency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: true),
                    ImpressionGoal = table.Column<long>(type: "bigint", nullable: true),
                    EvenPacing = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Terms = table.Column<string>(type: "longtext", maxLength: 100000, nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_campaigns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ads_campaigns_ads_advertisers_AdvertiserId",
                        column: x => x.AdvertiserId,
                        principalTable: "ads_advertisers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_creatives",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CampaignId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    Width = table.Column<int>(type: "int", nullable: true),
                    Height = table.Column<int>(type: "int", nullable: true),
                    Title = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    SponsorName = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: true),
                    Alt = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ImageUrl = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    ImageFileId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    ClickUrl = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "varchar(12)", maxLength: 12, nullable: false),
                    RejectReason = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    ReviewedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UpdatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_creatives", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ads_creatives_ads_campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "ads_campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ads_advertisers_TenantId",
                table: "ads_advertisers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_advertisers_TenantId_Name",
                table: "ads_advertisers",
                columns: new[] { "TenantId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_ads_booking_ledgers_TenantId",
                table: "ads_booking_ledgers",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ads_campaigns_AdvertiserId",
                table: "ads_campaigns",
                column: "AdvertiserId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_campaigns_TenantId",
                table: "ads_campaigns",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_campaigns_TenantId_Pricing_ToDay",
                table: "ads_campaigns",
                columns: new[] { "TenantId", "Pricing", "ToDay" });

            migrationBuilder.CreateIndex(
                name: "IX_ads_changes_TenantId",
                table: "ads_changes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_changes_TenantId_Kind_EntityId",
                table: "ads_changes",
                columns: new[] { "TenantId", "Kind", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ads_creatives_CampaignId",
                table: "ads_creatives",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_creatives_TenantId",
                table: "ads_creatives",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_creatives_TenantId_CampaignId",
                table: "ads_creatives",
                columns: new[] { "TenantId", "CampaignId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ads_booking_ledgers");

            migrationBuilder.DropTable(
                name: "ads_changes");

            migrationBuilder.DropTable(
                name: "ads_creatives");

            migrationBuilder.DropTable(
                name: "ads_campaigns");

            migrationBuilder.DropTable(
                name: "ads_advertisers");
        }
    }
}
