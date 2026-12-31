using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>The account each card of a statement goes to, by its last four digits.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261231000001_StatementCards")]
    public partial class StatementCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StatementCards",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Ending = table.Column<string>(type: "varchar(4)", unicode: false, maxLength: 4, nullable: false),
                    AccountID = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementCards", x => new { x.ResourceID, x.Ending });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StatementCards");
        }
    }
}
