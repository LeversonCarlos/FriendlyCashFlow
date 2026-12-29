using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The reports no longer compare anything with economic indices, so the table that kept their rates goes away.
    /// It only ever held a copy of public figures, and nothing the previous versions use is touched.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261229000000_IndexRatesRemoved")]
    public partial class IndexRatesRemoved : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IndexRates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IndexRates",
                columns: table => new
                {
                    IndexCode = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    Year = table.Column<short>(type: "smallint", nullable: false),
                    Month = table.Column<short>(type: "smallint", nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(9,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IndexRates", x => new { x.IndexCode, x.Year, x.Month });
                });
        }
    }
}
