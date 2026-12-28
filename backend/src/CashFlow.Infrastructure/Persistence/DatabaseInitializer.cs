using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace CashFlow.Infrastructure.Persistence;

/// <summary>
/// Brings a database to the current schema whatever its starting point:
/// <list type="bullet">
/// <item>a database of the previous version — its tables are adopted as they are and only the new tables are created;</item>
/// <item>an empty or missing database — everything is created, and the legacy migration history is written too,
/// so the previous version also accepts the database.</item>
/// </list>
/// </summary>
public sealed class DatabaseInitializer(AppDbContext db, ILogger<DatabaseInitializer> logger)
{
   /// <summary>Migration that creates the tables of the previous versions.</summary>
   public const string BaselineMigration = "20261227000000_LegacyBaseline";

   /// <summary>Every migration of the previous version, which checks this list on start-up.</summary>
   private static readonly string[] LegacyMigrations =
   [
      "20190808222112_Initial", "20190808222640_Accounts", "20190808222956_Categories", "20190815124223_User",
      "20190820132831_PasswordSize", "20190820132931_Indexes", "20190820140237_Resources", "20190820173708_Token",
      "20190830133623_Entries", "20200122141432_Categories_200122", "20200202224612_Entries_200202", "20210817000251_Budget"
   ];

   public async Task InitializeAsync(CancellationToken ct = default)
   {
      var creator = db.GetService<IRelationalDatabaseCreator>();
      if (await creator.ExistsAsync(ct) && await TableExistsAsync("v6_dataEntries", ct))
      {
         logger.LogInformation("Database of a previous version found: adopting its tables.");
         await AdoptLegacyTablesAsync(ct);
      }

      await db.Database.MigrateAsync(ct);
      await WriteLegacyHistoryAsync(ct);
   }

   /// <summary>Records the baseline as applied, so the migration does not try to create tables that already exist.</summary>
   private async Task AdoptLegacyTablesAsync(CancellationToken ct)
   {
      // Only constants of this assembly are interpolated; identifiers cannot be sent as parameters.
#pragma warning disable EF1002
      await db.Database.ExecuteSqlRawAsync($"""
         IF OBJECT_ID(N'[{AppDbContext.MigrationsHistoryTable}]') IS NULL
            CREATE TABLE [{AppDbContext.MigrationsHistoryTable}] (
               [MigrationId] nvarchar(150) NOT NULL CONSTRAINT [PK_{AppDbContext.MigrationsHistoryTable}] PRIMARY KEY,
               [ProductVersion] nvarchar(32) NOT NULL);
         IF NOT EXISTS (SELECT 1 FROM [{AppDbContext.MigrationsHistoryTable}] WHERE [MigrationId] = N'{BaselineMigration}')
            INSERT INTO [{AppDbContext.MigrationsHistoryTable}] ([MigrationId], [ProductVersion]) VALUES (N'{BaselineMigration}', N'{ProductInfo.GetVersion()}');
         """, ct);
#pragma warning restore EF1002
   }

   private async Task WriteLegacyHistoryAsync(CancellationToken ct)
   {
      await db.Database.ExecuteSqlRawAsync("""
         IF OBJECT_ID(N'[v6_MigrationsHistory]') IS NULL
            CREATE TABLE [v6_MigrationsHistory] (
               [MigrationId] nvarchar(150) NOT NULL CONSTRAINT [PK_v6_MigrationsHistory] PRIMARY KEY,
               [ProductVersion] nvarchar(32) NOT NULL);
         """, ct);
      foreach (var migration in LegacyMigrations)
         await db.Database.ExecuteSqlAsync($"""
            IF NOT EXISTS (SELECT 1 FROM [v6_MigrationsHistory] WHERE [MigrationId] = {migration})
               INSERT INTO [v6_MigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ({migration}, N'3.1.1');
            """, ct);
   }

   private async Task<bool> TableExistsAsync(string table, CancellationToken ct) =>
      await db.Database.SqlQuery<int>($"SELECT CASE WHEN OBJECT_ID({table}) IS NULL THEN 0 ELSE 1 END AS [Value]").SingleAsync(ct) == 1;
}
