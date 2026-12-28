using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;
using CashFlow.Application.Insights;
using CashFlow.Infrastructure.Insights;
using CashFlow.Application.Ledger;
using CashFlow.Infrastructure.Persistence;
using CashFlow.Application.Statements;
using CashFlow.Infrastructure.Security;
using CashFlow.Infrastructure.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CashFlow.Infrastructure;

public static class DependencyInjection
{
   public const string ConnectionStringName = "Default";

   public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
   {
      services.AddOptions<AuthOptions>()
         .Bind(configuration.GetSection(AuthOptions.Section))
         .Validate(x => x.JwtSecret.Length >= 32, "Auth:JwtSecret must have at least 32 characters. Set it with user-secrets or the Auth__JwtSecret environment variable.")
         .ValidateOnStart();
      services.AddOptions<CompatibilityOptions>().Bind(configuration.GetSection(CompatibilityOptions.Section));

      var connectionString = configuration.GetConnectionString(ConnectionStringName)
         ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
      var compatibilityLevel = configuration.GetValue("Database:CompatibilityLevel", SqlServer.DefaultCompatibilityLevel);
      services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString, compatibilityLevel));
      services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
      services.AddScoped<DatabaseInitializer>();

      services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
      services.AddSingleton<ILegacyPasswordHasher, LegacyPasswordHasher>();
      services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
      services.AddSingleton<IPdfTextReader, PdfTextReader>();
      services.AddHttpClient<IIndexRateSource, BancoCentralIndexSource>(http =>
      {
         http.BaseAddress = new Uri(BancoCentralIndexSource.BaseAddress);
         http.Timeout = BancoCentralIndexSource.Timeout;
         http.MaxResponseContentBufferSize = BancoCentralIndexSource.MaxResponseBytes;
      });
      return services;
   }
}

internal static class SqlServer
{
   /// <summary>SQL Server 2016, the oldest engine the previous version is known to run on (and LocalDB's default).</summary>
   public const int DefaultCompatibilityLevel = 130;

   public static DbContextOptionsBuilder UseSqlServer(this DbContextOptionsBuilder options, string connectionString, int compatibilityLevel) =>
      options.UseSqlServer(connectionString, sql => sql
         .MigrationsHistoryTable(AppDbContext.MigrationsHistoryTable)
         .UseCompatibilityLevel(compatibilityLevel));
}

/// <summary>Lets <c>dotnet ef</c> build the context without starting the API.</summary>
internal sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
   public AppDbContext CreateDbContext(string[] args)
   {
      var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
         ?? @"Server=(localdb)\MSSQLLocalDB;Database=FriendlyCashFlowV8;Trusted_Connection=True;TrustServerCertificate=True";
      var options = new DbContextOptionsBuilder<AppDbContext>();
      SqlServer.UseSqlServer(options, connectionString, SqlServer.DefaultCompatibilityLevel);
      return new AppDbContext(options.Options, new CurrentUser(), new LedgerChanges(), new ChangeJournal());
   }
}
