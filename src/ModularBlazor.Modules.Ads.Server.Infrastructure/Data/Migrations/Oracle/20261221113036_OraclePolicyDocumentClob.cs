using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModularBlazor.Modules.Ads.Server.Infrastructure.Data.Migrations.Oracle
{
    /// <summary>
    /// The settings JSON (<c>Document</c> of the policy and of each saved version) was created as NVARCHAR2(2000), which real
    /// settings outgrow. Oracle cannot change a NVARCHAR2 column to a CLOB in place (ORA-22859), so each column is
    /// replaced: add an NCLOB, copy, drop the old one, rename, make it required again.
    /// </summary>
    public partial class OraclePolicyDocumentClob : Migration
    {
        private static readonly string[] Tables = ["ads_policies", "ads_policy_versions"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in Tables)
            {
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" ADD (\"DocumentClob\" NCLOB)");
                migrationBuilder.Sql($"UPDATE \"{table}\" SET \"DocumentClob\" = \"Document\"");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" DROP COLUMN \"Document\"");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" RENAME COLUMN \"DocumentClob\" TO \"Document\"");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" MODIFY (\"Document\" NOT NULL)");
            }
        }

        /// <summary>Back to NVARCHAR2(2000): a document longer than that is cut (the reason this migration exists).</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in Tables)
            {
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" ADD (\"DocumentText\" NVARCHAR2(2000))");
                migrationBuilder.Sql($"UPDATE \"{table}\" SET \"DocumentText\" = TO_NCHAR(DBMS_LOB.SUBSTR(\"Document\", 2000, 1))");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" DROP COLUMN \"Document\"");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" RENAME COLUMN \"DocumentText\" TO \"Document\"");
                migrationBuilder.Sql($"ALTER TABLE \"{table}\" MODIFY (\"Document\" NOT NULL)");
            }
        }
    }
}
