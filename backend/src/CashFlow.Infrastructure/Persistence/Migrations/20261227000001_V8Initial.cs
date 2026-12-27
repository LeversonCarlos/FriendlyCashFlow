using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Tables introduced by v8. Additive only: nothing the previous versions use is touched.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261227000001_V8Initial")]
    public partial class V8Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "v8_ApiTokens",
                columns: table => new
                {
                    ApiTokenID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Prefix = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Scopes = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastUsedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_ApiTokens", x => x.ApiTokenID);
                });

            migrationBuilder.CreateTable(
                name: "v8_AuditLog",
                columns: table => new
                {
                    AuditLogID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorType = table.Column<short>(type: "smallint", nullable: false),
                    ActorID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    ActorName = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Action = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    EntityID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_AuditLog", x => x.AuditLogID);
                });

            migrationBuilder.CreateTable(
                name: "v8_CategoryBudgets",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    CategoryID = table.Column<long>(type: "bigint", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_CategoryBudgets", x => new { x.ResourceID, x.CategoryID });
                });

            migrationBuilder.CreateTable(
                name: "v8_RefreshTokens",
                columns: table => new
                {
                    RefreshTokenID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    FamilyID = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_RefreshTokens", x => x.RefreshTokenID);
                });

            migrationBuilder.CreateTable(
                name: "v8_UserCredentials",
                columns: table => new
                {
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    PasswordHash = table.Column<string>(type: "varchar(256)", unicode: false, maxLength: 256, nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false),
                    LockoutEnd = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_UserCredentials", x => x.UserID);
                });

            migrationBuilder.CreateTable(
                name: "v8_WorkspaceMembers",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Role = table.Column<short>(type: "smallint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_WorkspaceMembers", x => new { x.ResourceID, x.UserID });
                });

            migrationBuilder.CreateTable(
                name: "v8_Workspaces",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v8_Workspaces", x => x.ResourceID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_v8_ApiTokens_ResourceID_UserID",
                table: "v8_ApiTokens",
                columns: new[] { "ResourceID", "UserID" });

            migrationBuilder.CreateIndex(
                name: "IX_v8_ApiTokens_TokenHash",
                table: "v8_ApiTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_v8_AuditLog_ResourceID_AuditLogID",
                table: "v8_AuditLog",
                columns: new[] { "ResourceID", "AuditLogID" });

            migrationBuilder.CreateIndex(
                name: "IX_v8_RefreshTokens_FamilyID",
                table: "v8_RefreshTokens",
                column: "FamilyID");

            migrationBuilder.CreateIndex(
                name: "IX_v8_RefreshTokens_TokenHash",
                table: "v8_RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_v8_RefreshTokens_UserID",
                table: "v8_RefreshTokens",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_v8_WorkspaceMembers_UserID",
                table: "v8_WorkspaceMembers",
                column: "UserID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "v8_ApiTokens");

            migrationBuilder.DropTable(
                name: "v8_AuditLog");

            migrationBuilder.DropTable(
                name: "v8_CategoryBudgets");

            migrationBuilder.DropTable(
                name: "v8_RefreshTokens");

            migrationBuilder.DropTable(
                name: "v8_UserCredentials");

            migrationBuilder.DropTable(
                name: "v8_WorkspaceMembers");

            migrationBuilder.DropTable(
                name: "v8_Workspaces");
        }
    }
}
