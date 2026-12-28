using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The language model each workspace chose, with the key of its provider encrypted. Additive only:
    /// nothing the previous versions use is touched.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228000000_V8Assistant")]
    public partial class V8Assistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "v8_AssistantSettings",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Provider = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    Endpoint = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    Model = table.Column<string>(type: "varchar(120)", unicode: false, maxLength: 120, nullable: false),
                    KeyCipher = table.Column<string>(type: "varchar(2000)", unicode: false, maxLength: 2000, nullable: false),
                    KeyHint = table.Column<string>(type: "varchar(8)", unicode: false, maxLength: 8, nullable: false),
                    KeyRegisteredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_AssistantSettings", x => x.ResourceID);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "v8_AssistantSettings");
        }
    }
}
