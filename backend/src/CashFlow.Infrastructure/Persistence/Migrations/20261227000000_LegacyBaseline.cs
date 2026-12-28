using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CashFlow.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Tables of the previous versions, exactly as their own migrations left them. On a database that
    /// already has them this migration is recorded as applied without running (see DatabaseInitializer).
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261227000000_LegacyBaseline")]
    public partial class LegacyBaseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "v6_dataAccounts",
                columns: table => new
                {
                    AccountID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    ClosingDay = table.Column<short>(type: "smallint", nullable: true),
                    DueDay = table.Column<short>(type: "smallint", nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataAccounts", x => x.AccountID);
                });

            migrationBuilder.CreateTable(
                name: "v6_dataBalance",
                columns: table => new
                {
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    AccountID = table.Column<long>(type: "bigint", nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TotalValue = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    PaidValue = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataBalance", x => new { x.ResourceID, x.AccountID, x.Date });
                });

            migrationBuilder.CreateTable(
                name: "v6_dataCategories",
                columns: table => new
                {
                    CategoryID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    ParentID = table.Column<long>(type: "bigint", nullable: true),
                    HierarchyText = table.Column<string>(type: "varchar(4000)", unicode: false, maxLength: 4000, nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataCategories", x => x.CategoryID);
                });

            migrationBuilder.CreateTable(
                name: "v6_dataEntries",
                columns: table => new
                {
                    EntryID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    AccountID = table.Column<long>(type: "bigint", nullable: true),
                    SearchDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    CategoryID = table.Column<long>(type: "bigint", nullable: true),
                    PatternID = table.Column<long>(type: "bigint", nullable: true),
                    RecurrencyID = table.Column<long>(type: "bigint", nullable: true),
                    RecurrencyItem = table.Column<short>(type: "smallint", nullable: true),
                    RecurrencyTotal = table.Column<short>(type: "smallint", nullable: true),
                    TransferID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: true),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EntryValue = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    Paid = table.Column<bool>(type: "bit", nullable: false),
                    PayDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Sorting = table.Column<decimal>(type: "decimal(20,10)", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataEntries", x => x.EntryID);
                });

            migrationBuilder.CreateTable(
                name: "v6_dataRecurrencies",
                columns: table => new
                {
                    RecurrencyID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    PatternID = table.Column<long>(type: "bigint", nullable: false),
                    AccountID = table.Column<long>(type: "bigint", nullable: false),
                    EntryValue = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    EntryDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false),
                    InitialDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataRecurrencies", x => x.RecurrencyID);
                });

            migrationBuilder.CreateTable(
                name: "v6_identityUserResources",
                columns: table => new
                {
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_identityUserResources", x => new { x.UserID, x.ResourceID });
                });

            migrationBuilder.CreateTable(
                name: "v6_identityUserRoles",
                columns: table => new
                {
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    RoleID = table.Column<string>(type: "varchar(15)", unicode: false, maxLength: 15, nullable: false),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_identityUserRoles", x => new { x.UserID, x.RoleID });
                });

            migrationBuilder.CreateTable(
                name: "v6_identityUsers",
                columns: table => new
                {
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    UserName = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    PasswordHash = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    SelectedResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: true),
                    JoinDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_identityUsers", x => x.UserID);
                });

            migrationBuilder.CreateTable(
                name: "v6_identityUserTokens",
                columns: table => new
                {
                    UserID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    RefreshToken = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    ExpirationDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_identityUserTokens", x => new { x.UserID, x.RefreshToken });
                });

            migrationBuilder.CreateTable(
                name: "v6_dataPatterns",
                columns: table => new
                {
                    PatternID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    CategoryID = table.Column<long>(type: "bigint", nullable: false),
                    Text = table.Column<string>(type: "varchar(500)", unicode: false, maxLength: 500, nullable: false),
                    Count = table.Column<short>(type: "smallint", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataPatterns", x => x.PatternID);
                    table.ForeignKey(
                        name: "FK_v6_dataPatterns_v6_dataCategories_CategoryID",
                        column: x => x.CategoryID,
                        principalTable: "v6_dataCategories",
                        principalColumn: "CategoryID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "v6_dataBudget",
                columns: table => new
                {
                    BudgetID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceID = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    PatternID = table.Column<long>(type: "bigint", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(15,2)", nullable: false),
                    RowStatus = table.Column<short>(type: "smallint", nullable: false),
                    RowDate = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_v6_dataBudget", x => x.BudgetID);
                    table.ForeignKey(
                        name: "FK_v6_dataBudget_v6_dataPatterns_PatternID",
                        column: x => x.PatternID,
                        principalTable: "v6_dataPatterns",
                        principalColumn: "PatternID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "v6_dataAccounts_index_Search",
                table: "v6_dataAccounts",
                columns: new[] { "RowStatus", "ResourceID", "AccountID", "Text" });

            migrationBuilder.CreateIndex(
                name: "v6_dataBalance_index_Search",
                table: "v6_dataBalance",
                columns: new[] { "RowStatus", "ResourceID", "Date", "AccountID" });

            migrationBuilder.CreateIndex(
                name: "IX_v6_dataBudget_PatternID",
                table: "v6_dataBudget",
                column: "PatternID");

            migrationBuilder.CreateIndex(
                name: "v6_dataBudget_index_Search",
                table: "v6_dataBudget",
                columns: new[] { "RowStatus", "ResourceID", "PatternID" })
                .Annotation("SqlServer:Include", new[] { "BudgetID", "Value" });

            migrationBuilder.CreateIndex(
                name: "v6_dataCategories_index_Parent",
                table: "v6_dataCategories",
                columns: new[] { "RowStatus", "ResourceID", "Type", "ParentID", "CategoryID", "Text" });

            migrationBuilder.CreateIndex(
                name: "v6_dataCategories_index_Search",
                table: "v6_dataCategories",
                columns: new[] { "RowStatus", "ResourceID", "Type", "CategoryID", "HierarchyText" });

            migrationBuilder.CreateIndex(
                name: "v6_dataEntries_index_SearchDate",
                table: "v6_dataEntries",
                columns: new[] { "RowStatus", "ResourceID", "AccountID", "SearchDate" })
                .Annotation("SqlServer:Include", new[] { "EntryID", "Type", "TransferID", "EntryValue", "Paid" });

            migrationBuilder.CreateIndex(
                name: "v6_dataEntries_index_SearchRecurrency",
                table: "v6_dataEntries",
                column: "RecurrencyID");

            migrationBuilder.CreateIndex(
                name: "v6_dataEntries_index_SearchText",
                table: "v6_dataEntries",
                columns: new[] { "RowStatus", "ResourceID", "AccountID", "Text" });

            migrationBuilder.CreateIndex(
                name: "v6_dataEntries_index_SearchTransfer",
                table: "v6_dataEntries",
                columns: new[] { "RowStatus", "ResourceID", "TransferID" });

            migrationBuilder.CreateIndex(
                name: "IX_v6_dataPatterns_CategoryID",
                table: "v6_dataPatterns",
                column: "CategoryID");

            migrationBuilder.CreateIndex(
                name: "v6_dataPatterns_index_Search",
                table: "v6_dataPatterns",
                columns: new[] { "RowStatus", "ResourceID", "Type", "CategoryID", "Text" });

            migrationBuilder.CreateIndex(
                name: "v6_dataRecurrencies_index_Search",
                table: "v6_dataRecurrencies",
                columns: new[] { "RowStatus", "ResourceID", "RecurrencyID" });

            migrationBuilder.CreateIndex(
                name: "v6_identityUserResources_index_Search",
                table: "v6_identityUserResources",
                columns: new[] { "RowStatus", "UserID", "ResourceID" });

            migrationBuilder.CreateIndex(
                name: "v6_identityUserRoles_index_Search",
                table: "v6_identityUserRoles",
                columns: new[] { "RowStatus", "UserID", "ResourceID", "RoleID" });

            migrationBuilder.CreateIndex(
                name: "v6_identityUsers_index_Login",
                table: "v6_identityUsers",
                columns: new[] { "RowStatus", "UserName", "PasswordHash" });

            migrationBuilder.CreateIndex(
                name: "v6_identityUsers_index_UserID",
                table: "v6_identityUsers",
                columns: new[] { "RowStatus", "UserID" });

            migrationBuilder.CreateIndex(
                name: "v6_identityUserTokens_index_Search",
                table: "v6_identityUserTokens",
                column: "RefreshToken");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "v6_dataAccounts");

            migrationBuilder.DropTable(
                name: "v6_dataBalance");

            migrationBuilder.DropTable(
                name: "v6_dataBudget");

            migrationBuilder.DropTable(
                name: "v6_dataEntries");

            migrationBuilder.DropTable(
                name: "v6_dataRecurrencies");

            migrationBuilder.DropTable(
                name: "v6_identityUserResources");

            migrationBuilder.DropTable(
                name: "v6_identityUserRoles");

            migrationBuilder.DropTable(
                name: "v6_identityUsers");

            migrationBuilder.DropTable(
                name: "v6_identityUserTokens");

            migrationBuilder.DropTable(
                name: "v6_dataPatterns");

            migrationBuilder.DropTable(
                name: "v6_dataCategories");
        }
    }
}
