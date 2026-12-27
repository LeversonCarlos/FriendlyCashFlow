using CashFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace CashFlow.IntegrationTests.Support;

/// <summary>
/// Hosts the real API in memory over a real SQL Server database, created for the test run and dropped at the end.
/// The server comes from <c>FCF_TEST_SQLSERVER</c> (a connection string) or, by default, LocalDB.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
   public const string LegacySalt = "MyPasswordSalt";

   public string ConnectionString { get; } = new SqlConnectionStringBuilder(
      Environment.GetEnvironmentVariable("FCF_TEST_SQLSERVER") ?? @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True")
   {
      InitialCatalog = $"Tests_FriendlyCashFlowV8_{Guid.NewGuid():N}"
   }.ConnectionString;

   protected override void ConfigureWebHost(IWebHostBuilder builder)
   {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Default", ConnectionString);
      builder.UseSetting("Auth:JwtSecret", "integration-tests-signing-key-0123456789abcdef");
      builder.UseSetting("Compatibility:LegacyPasswordSalt", LegacySalt);
      builder.UseSetting("RateLimiting:PerMinute", "1000000");
      builder.UseSetting("RateLimiting:AuthPerMinute", "1000000");
   }

   /// <summary>Signs up a brand-new user. Each one gets a workspace of their own, which keeps the tests independent.</summary>
   public async Task<ApiSession> RegisterAsync(string name = "Ana")
   {
      var session = new ApiSession(CreateClient());
      await session.RegisterAsync(name, $"{Guid.NewGuid():N}@example.com", ApiSession.DefaultPassword);
      return session;
   }

   public ApiSession Anonymous() => new(CreateClient());

   public async Task<T> QueryScalarAsync<T>(string sql, params SqlParameter[] parameters)
   {
      await using var connection = new SqlConnection(ConnectionString);
      await connection.OpenAsync();
      await using var command = new SqlCommand(sql, connection);
      command.Parameters.AddRange(parameters);
      return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T));
   }

   public async Task ExecuteAsync(string sql, params SqlParameter[] parameters)
   {
      await using var connection = new SqlConnection(ConnectionString);
      await connection.OpenAsync();
      await using var command = new SqlCommand(sql, connection);
      command.Parameters.AddRange(parameters);
      await command.ExecuteNonQueryAsync();
   }

   public Task InitializeAsync()
   {
      _ = Server; // starts the host, which creates and migrates the database
      return Task.CompletedTask;
   }

   async Task IAsyncLifetime.DisposeAsync()
   {
      await using (var scope = Services.CreateAsyncScope())
         await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
      await base.DisposeAsync();
   }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
   public const string Name = "api";
}
