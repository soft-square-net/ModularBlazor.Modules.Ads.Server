using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class InitialAds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_gam_sync_runs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    RunBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    RunAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DryRun = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Succeeded = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SettingsVersion = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<int>(type: "int", nullable: false),
                    Updated = table.Column<int>(type: "int", nullable: false),
                    Unchanged = table.Column<int>(type: "int", nullable: false),
                    Deactivated = table.Column<int>(type: "int", nullable: false),
                    Summary = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_gam_sync_runs", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_off_posts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PublicId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    SetBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    SetAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_off_posts", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_policies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Document = table.Column<string>(type: "longtext", nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_policies", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ads_policy_versions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    PolicyId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Document = table.Column<string>(type: "longtext", nullable: false),
                    SavedBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    SavedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Comment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ads_policy_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ads_policy_versions_ads_policies_PolicyId",
                        column: x => x.PolicyId,
                        principalTable: "ads_policies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ads_gam_sync_runs_TenantId",
                table: "ads_gam_sync_runs",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_gam_sync_runs_TenantId_RunAt",
                table: "ads_gam_sync_runs",
                columns: new[] { "TenantId", "RunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ads_off_posts_TenantId",
                table: "ads_off_posts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_off_posts_TenantId_PublicId",
                table: "ads_off_posts",
                columns: new[] { "TenantId", "PublicId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ads_policies_TenantId",
                table: "ads_policies",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ads_policy_versions_PolicyId",
                table: "ads_policy_versions",
                column: "PolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_policy_versions_TenantId",
                table: "ads_policy_versions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ads_policy_versions_TenantId_Number",
                table: "ads_policy_versions",
                columns: new[] { "TenantId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ads_gam_sync_runs");

            migrationBuilder.DropTable(
                name: "ads_off_posts");

            migrationBuilder.DropTable(
                name: "ads_policy_versions");

            migrationBuilder.DropTable(
                name: "ads_policies");
        }
    }
}
