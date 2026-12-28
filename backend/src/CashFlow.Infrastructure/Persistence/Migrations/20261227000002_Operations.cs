using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Rounds of work and undo in the audit trail, what statements taught about descriptions, and public
    /// price indices. Additive only: nothing the previous versions use is touched.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261227000002_Operations")]
    public partial class Operations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChangeCount",
                table: "AuditLog",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "OperationID",
                table: "AuditLog",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "OperationNote",
                table: "AuditLog",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UndoneAt",
                table: "AuditLog",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UndoneByOperationID",
                table: "AuditLog",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UndoneCount",
                table: "AuditLog",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Records written before operations existed: each one is a round of its own.
            migrationBuilder.Sql("UPDATE AuditLog SET OperationID = CONCAT('pre-', AuditLogID) WHERE OperationID = ''");

            migrationBuilder.CreateTable(
                name: "AuditChanges",
                columns: table => new
                {
                    AuditChangeID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    AuditLogID = table.Column<long>(type: "bigint", nullable: false),
                    EntityType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    EntityID = table.Column<long>(type: "bigint", nullable: false),
                    Before = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    After = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UndoneAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UndoneByOperationID = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    RestoredAs = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditChanges", x => x.AuditChangeID);
                    table.ForeignKey(
                        name: "FK_AuditChanges_AuditLog_AuditLogID",
                        column: x => x.AuditLogID,
                        principalTable: "AuditLog",
                        principalColumn: "AuditLogID",
                        onDelete: ReferentialAction.Cascade);
                });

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

            migrationBuilder.CreateTable(
                name: "StatementAliases",
                columns: table => new
                {
                    StatementAliasID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Key = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    CategoryID = table.Column<long>(type: "bigint", nullable: true),
                    Uses = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StatementAliases", x => x.StatementAliasID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_ResourceID_At",
                table: "AuditLog",
                columns: new[] { "ResourceID", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLog_ResourceID_OperationID",
                table: "AuditLog",
                columns: new[] { "ResourceID", "OperationID" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditChanges_AuditLogID",
                table: "AuditChanges",
                column: "AuditLogID");

            migrationBuilder.CreateIndex(
                name: "IX_AuditChanges_ResourceID_EntityType_EntityID",
                table: "AuditChanges",
                columns: new[] { "ResourceID", "EntityType", "EntityID" });

            migrationBuilder.CreateIndex(
                name: "IX_StatementAliases_ResourceID_Type_Key",
                table: "StatementAliases",
                columns: new[] { "ResourceID", "Type", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditChanges");

            migrationBuilder.DropTable(
                name: "IndexRates");

            migrationBuilder.DropTable(
                name: "StatementAliases");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_ResourceID_At",
                table: "AuditLog");

            migrationBuilder.DropIndex(
                name: "IX_AuditLog_ResourceID_OperationID",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "ChangeCount",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "OperationID",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "OperationNote",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "UndoneAt",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "UndoneByOperationID",
                table: "AuditLog");

            migrationBuilder.DropColumn(
                name: "UndoneCount",
                table: "AuditLog");
        }
    }
}
