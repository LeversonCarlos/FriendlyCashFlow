using CashFlow.Application.Assistant;
using CashFlow.Application.Insights;
using CashFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CashFlow.IntegrationTests.Support;

/// <summary>FCF_TEST_SQLSERVER or, by default, LocalDB.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
   public const string LegacySalt = "MyPasswordSalt";

   public string ConnectionString { get; } = new SqlConnectionStringBuilder(
      Environment.GetEnvironmentVariable("FCF_TEST_SQLSERVER") ?? @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True")
   {
      Encrypt = true,
      InitialCatalog = $"Tests_FriendlyCashFlow_{Guid.NewGuid():N}"
   }.ConnectionString;

   protected override void ConfigureWebHost(IWebHostBuilder builder)
   {
      builder.UseEnvironment("Development");
      builder.UseSetting("ConnectionStrings:Default", ConnectionString);
      builder.UseSetting("Auth:JwtSecret", "integration-tests-signing-key-0123456789abcdef");
      builder.UseSetting("Compatibility:LegacyPasswordSalt", LegacySalt);
      builder.UseSetting("RateLimiting:PerMinute", "1000000");
      builder.UseSetting("RateLimiting:AuthPerMinute", "1000000");
      builder.ConfigureTestServices(services =>
      {
         services.RemoveAll<ILanguageModel>();
         services.AddSingleton<ILanguageModel>(Model);
      });
   }

   public FakeLanguageModel Model { get; } = new();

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
      _ = Server;
      return Task.CompletedTask;
   }

   async Task IAsyncLifetime.DisposeAsync()
   {
      await using (var scope = Services.CreateAsyncScope())
         await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
      await base.DisposeAsync();
   }
}

public sealed class FakeLanguageModel : ILanguageModel
{
   public string Answer { get; set; } = """{"ok":true}""";
   public IReadOnlyList<string> Models { get; set; } = ["modelo-grande", "modelo-pequeno"];
   public AssistantFailure? Failure { get; set; }
   public List<(AssistantConnection Connection, string Instructions, string Content)> Asked { get; } = [];
   public List<AssistantConnection> Listed { get; } = [];

   public void Reset()
   {
      (Answer, Failure) = ("""{"ok":true}""", null);
      Asked.Clear();
      Listed.Clear();
   }

   public Task<string> AskAsync(AssistantConnection connection, string instructions, string content, CancellationToken ct)
   {
      Asked.Add((connection, instructions, content));
      return Failure is { } failure ? throw new AssistantException(failure) : Task.FromResult(Answer);
   }

   public Task<IReadOnlyList<string>> ModelsAsync(AssistantConnection connection, CancellationToken ct)
   {
      Listed.Add(connection);
      return Failure is { } failure ? throw new AssistantException(failure) : Task.FromResult(Models);
   }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
   public const string Name = "api";
}
