using System.Net;
using System.Security.Cryptography;
using System.Text;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.Entries;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using Microsoft.Data.SqlClient;

namespace CashFlow.IntegrationTests;

/// <summary>
/// The promise of v8: it works on the database of the previous version and leaves it valid for that version.
/// These tests play the legacy application by reading and writing its tables directly.
/// </summary>
[Collection(ApiCollection.Name)]
public class LegacyCompatibilityTests(ApiFactory api)
{
   private static readonly DateOnly Day = new(2026, 8, 14);

   [Fact]
   public async Task A_user_of_the_previous_version_signs_in_and_finds_their_data()
   {
      var legacy = await SeedLegacyUserAsync("Senha@Antiga1");

      var session = api.Anonymous();
      await session.LoginAsync(legacy.Email, "Senha@Antiga1");

      // The legacy resource became the workspace, with the role the user had.
      Assert.Equal(legacy.ResourceId, session.User.Workspace.Id);
      Assert.Equal(WorkspaceRole.Owner, session.User.Workspace.Role);
      var account = Assert.Single(await session.Get<List<AccountDto>>("accounts"));
      Assert.Equal(("Conta legada", -150m), (account.Text, account.Balance));
      Assert.Equal("Mercado legado", Assert.Single((await session.Get<EntrySearchResult>("entries")).Items).Text);
   }

   [Fact]
   public async Task The_weak_legacy_hash_is_replaced_on_the_first_sign_in_and_a_wrong_password_still_fails()
   {
      var legacy = await SeedLegacyUserAsync("Senha@Antiga1");
      await api.Anonymous().Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/login", new LoginRequest(legacy.Email, "Senha@Errada1"));
      Assert.Equal(string.Empty, await StoredHashAsync(legacy.UserId));

      await api.Anonymous().LoginAsync(legacy.Email, "Senha@Antiga1");
      Assert.StartsWith("pbkdf2-sha256$", await StoredHashAsync(legacy.UserId));
      await api.Anonymous().LoginAsync(legacy.Email, "Senha@Antiga1");
   }

   [Fact]
   public async Task The_legacy_password_column_stays_usable_for_a_rollback()
   {
      var ana = await api.RegisterAsync();
      Assert.Equal(LegacyHash(ApiSession.DefaultPassword), await LegacyColumnAsync(ana.User.UserId));

      await ana.Call(HttpMethod.Post, "me/password", new ChangePasswordRequest(ApiSession.DefaultPassword, "NovaSenha#2027"));
      Assert.Equal(LegacyHash("NovaSenha#2027"), await LegacyColumnAsync(ana.User.UserId));
   }

   [Fact]
   public async Task A_user_created_in_v8_has_everything_the_previous_version_expects()
   {
      var ana = await api.RegisterAsync();
      var user = new SqlParameter("@user", ana.User.UserId);

      Assert.Equal(ana.User.Workspace.Id, await api.QueryScalarAsync<string>(
         "SELECT SelectedResourceID FROM v6_identityUsers WHERE UserID = @user AND RowStatus = 1", user));
      Assert.Equal(1, await api.QueryScalarAsync<int>(
         "SELECT COUNT(*) FROM v6_identityUserResources WHERE UserID = @user AND RowStatus = 1", new SqlParameter("@user", ana.User.UserId)));
      // One row per level up to the granted one, as the legacy authorization attributes look for the exact role.
      Assert.Equal(3, await api.QueryScalarAsync<int>(
         "SELECT COUNT(DISTINCT RoleID) FROM v6_identityUserRoles WHERE UserID = @user AND RowStatus = 1 AND RoleID IN ('Viewer', 'Editor', 'Owner')",
         new SqlParameter("@user", ana.User.UserId)));
   }

   [Fact]
   public async Task What_v8_writes_follows_the_derived_columns_of_the_previous_version()
   {
      var ana = await api.RegisterAsync();
      var account = await ana.Account("Conta");
      var other = await ana.Account("Outra");
      var category = await ana.Category("Conferência");
      var paid = await ana.Expense(account.Id, 80m, Day, "Paga", category.Id, paid: true);
      await ana.Expense(account.Id, 20m, Day.AddDays(3), "Pendente", category.Id);
      await ana.Income(account.Id, 500m, Day.AddMonths(1), "Mês seguinte", paid: true);
      await ana.Post<TransferDto>("transfers", new TransferInput(account.Id, other.Id, 50m, Day));
      await ana.Post<EntryDto>($"entries/{paid.Id}/pay", new { payDate = Day.AddDays(1).ToString("yyyy-MM-dd") });

      var resource = ana.User.Workspace.Id;

      // Dates are stored at the time of day the legacy client uses, and SearchDate is the pay date once paid.
      Assert.Equal(0, await CountAsync(resource, "v6_dataEntries WHERE ResourceID = @r AND CAST(DueDate AS time) <> '15:00:00'"));
      Assert.Equal(0, await CountAsync(resource, "v6_dataEntries WHERE ResourceID = @r AND SearchDate <> CASE WHEN Paid = 1 AND PayDate IS NOT NULL THEN PayDate ELSE DueDate END"));

      // Sorting = whole days since 1901 (15:00 rounds up) + the id as decimal fraction.
      Assert.Equal(0, await CountAsync(resource, """
         v6_dataEntries WHERE ResourceID = @r AND Sorting <>
            DATEDIFF(day, '1901-01-01', SearchDate) + 1 + CAST(EntryID AS decimal(30,10)) / POWER(CAST(10 AS decimal(30,10)), LEN(CAST(EntryID AS varchar(20))))
         """));

      // One balance row per account and month, equal to the sum of its entries; never one without entries.
      Assert.Equal(0, await CountAsync(resource, """
         v6_dataBalance b WHERE b.ResourceID = @r AND (DAY(b.Date) <> 1 OR CAST(b.Date AS time) <> '00:00:00'
            OR b.TotalValue <> (SELECT ISNULL(SUM(CASE WHEN e.Type = 2 THEN e.EntryValue ELSE -e.EntryValue END), 0) FROM v6_dataEntries e
                                WHERE e.RowStatus = 1 AND e.AccountID = b.AccountID AND e.SearchDate >= b.Date AND e.SearchDate < DATEADD(month, 1, b.Date))
            OR b.PaidValue <> (SELECT ISNULL(SUM(CASE WHEN e.Type = 2 THEN e.EntryValue ELSE -e.EntryValue END), 0) FROM v6_dataEntries e
                               WHERE e.RowStatus = 1 AND e.Paid = 1 AND e.AccountID = b.AccountID AND e.SearchDate >= b.Date AND e.SearchDate < DATEADD(month, 1, b.Date)))
         """));
      Assert.Equal(0, await CountAsync(resource, """
         v6_dataEntries e WHERE e.ResourceID = @r AND NOT EXISTS (SELECT 1 FROM v6_dataBalance b
            WHERE b.ResourceID = e.ResourceID AND b.AccountID = e.AccountID AND b.Date = DATEFROMPARTS(YEAR(e.SearchDate), MONTH(e.SearchDate), 1))
         """));

      // Patterns count the entries that use them; transfers have two settled legs and no category.
      Assert.Equal(0, await CountAsync(resource, "v6_dataPatterns p WHERE p.ResourceID = @r AND p.[Count] <> (SELECT COUNT(*) FROM v6_dataEntries e WHERE e.PatternID = p.PatternID)"));
      Assert.Equal(2, await CountAsync(resource, "v6_dataEntries WHERE ResourceID = @r AND TransferID IS NOT NULL AND Paid = 1 AND CategoryID IS NULL AND LEN(TransferID) = 32"));
   }

   [Fact]
   public async Task The_previous_version_finds_its_migration_history_and_no_changed_table()
   {
      Assert.Equal(12, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM v6_MigrationsHistory"));
      Assert.Equal(0, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM v8_MigrationsHistory WHERE MigrationId LIKE '%Initial' AND MigrationId NOT LIKE '%V8Initial'"));

      // v8 adds tables; it never adds a column to the ones it inherited.
      Assert.Equal(19, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'v6_dataEntries'"));
      Assert.Equal("varchar", await api.QueryScalarAsync<string>(
         "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'v6_dataEntries' AND COLUMN_NAME = 'Text'"));
      Assert.Equal(1, await api.QueryScalarAsync<int>("SELECT COUNT(*) FROM sys.indexes WHERE name = 'v6_dataEntries_index_SearchDate'"));
   }

   // ---- the legacy application, played by hand ----------------------------------------------------

   private sealed record LegacyUser(string UserId, string Email, string ResourceId);

   private async Task<LegacyUser> SeedLegacyUserAsync(string password)
   {
      var user = new LegacyUser(Guid.NewGuid().ToString(), $"{Guid.NewGuid():N}@legacy.example.com", Guid.NewGuid().ToString());
      await api.ExecuteAsync("""
         INSERT INTO v6_identityUsers (UserID, UserName, PasswordHash, Text, SelectedResourceID, JoinDate, RowStatus, RowDate)
            VALUES (@user, @email, @hash, 'Usuário legado', @resource, GETDATE(), 1, GETDATE());
         INSERT INTO v6_identityUserResources (UserID, ResourceID, RowStatus, RowDate) VALUES (@user, @resource, 1, GETDATE());
         INSERT INTO v6_identityUserRoles (UserID, RoleID, ResourceID, RowStatus, RowDate)
            VALUES (@user, 'Viewer', @resource, 1, GETDATE()), (@user, 'Editor', @resource, 1, GETDATE()), (@user, 'Owner', @resource, 1, GETDATE());

         DECLARE @account bigint;
         INSERT INTO v6_dataAccounts (ResourceID, Text, Type, Active, RowStatus, RowDate) VALUES (@resource, 'Conta legada', 1, 1, 1, GETDATE());
         SET @account = SCOPE_IDENTITY();
         INSERT INTO v6_dataEntries (ResourceID, Type, AccountID, SearchDate, Text, DueDate, EntryValue, Paid, PayDate, Sorting, RowStatus, RowDate)
            VALUES (@resource, 1, @account, '2026-05-10T15:00:00', 'Mercado legado', '2026-05-10T15:00:00', 150, 1, '2026-05-10T15:00:00', 45786.1, 1, GETDATE());
         INSERT INTO v6_dataBalance (ResourceID, AccountID, Date, TotalValue, PaidValue, RowStatus, RowDate)
            VALUES (@resource, @account, '2026-05-01', -150, -150, 1, GETDATE());
         """,
         new SqlParameter("@user", user.UserId), new SqlParameter("@email", user.Email),
         new SqlParameter("@hash", LegacyHash(password)), new SqlParameter("@resource", user.ResourceId));
      return user;
   }

   /// <summary>The algorithm of the previous version (Helpers/Crypt.cs), written independently of the code under test.</summary>
   private static string LegacyHash(string password)
   {
      var salt = new Queue<byte>(Encoding.ASCII.GetBytes(ApiFactory.LegacySalt));
      var text = new Queue<byte>(Encoding.ASCII.GetBytes(password));
      var merged = new List<byte>();
      while (salt.Count > 0 || text.Count > 0)
      {
         if (salt.Count > 0) merged.Add(salt.Dequeue());
         if (text.Count > 0) merged.Add(text.Dequeue());
      }
      return Convert.ToBase64String(MD5.HashData(merged.ToArray()));
   }

   private Task<string> StoredHashAsync(string userId) => api.QueryScalarAsync<string>(
      "SELECT ISNULL((SELECT PasswordHash FROM v8_UserCredentials WHERE UserID = @user), '')", new SqlParameter("@user", userId));

   private Task<string> LegacyColumnAsync(string userId) => api.QueryScalarAsync<string>(
      "SELECT PasswordHash FROM v6_identityUsers WHERE UserID = @user", new SqlParameter("@user", userId));

   private Task<int> CountAsync(string resourceId, string fromAndWhere) =>
      api.QueryScalarAsync<int>("SELECT COUNT(*) FROM " + fromAndWhere, new SqlParameter("@r", resourceId));
}
