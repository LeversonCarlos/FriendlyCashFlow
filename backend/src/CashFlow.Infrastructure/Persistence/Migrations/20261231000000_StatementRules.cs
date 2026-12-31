using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// A statement description may mean several things, told apart by the amount and the day of the week: what was
    /// learned keeps the amounts and days it was seen at, and the rules people write have a table of their own.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261231000000_StatementRules")]
    public partial class StatementRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StatementAliases_ResourceID_Type_Key",
                table: "StatementAliases");

            migrationBuilder.AddColumn<byte>(
                name: "Days",
                table: "StatementAliases",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.AddColumn<decimal>(
                name: "HighestValue",
                table: "StatementAliases",
                type: "decimal(15,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LowestValue",
                table: "StatementAliases",
                type: "decimal(15,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StatementRules",
                columns: table => new
                {
                    StatementRuleID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Key = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    MinValue = table.Column<decimal>(type: "decimal(15,2)", nullable: true),
                    MaxValue = table.Column<decimal>(type: "decimal(15,2)", nullable: true),
                    Days = table.Column<byte>(type: "tinyint", nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    CategoryID = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementRules", x => x.StatementRuleID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StatementAliases_ResourceID_Type_Key",
                table: "StatementAliases",
                columns: new[] { "ResourceID", "Type", "Key" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementRules_ResourceID_Type_Key",
                table: "StatementRules",
                columns: new[] { "ResourceID", "Type", "Key" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StatementRules");

            migrationBuilder.DropIndex(
                name: "IX_StatementAliases_ResourceID_Type_Key",
                table: "StatementAliases");

            migrationBuilder.DropColumn(
                name: "Days",
                table: "StatementAliases");

            migrationBuilder.DropColumn(
                name: "HighestValue",
                table: "StatementAliases");

            migrationBuilder.DropColumn(
                name: "LowestValue",
                table: "StatementAliases");

            migrationBuilder.CreateIndex(
                name: "IX_StatementAliases_ResourceID_Type_Key",
                table: "StatementAliases",
                columns: new[] { "ResourceID", "Type", "Key" },
                unique: true);
        }
    }
}
