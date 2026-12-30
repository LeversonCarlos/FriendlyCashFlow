using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CashFlow.Api.Endpoints;
using CashFlow.Api.Hosting;
using CashFlow.Api.Security;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Infrastructure.Persistence;
using CashFlow.Infrastructure.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Scalar.AspNetCore;

namespace CashFlow.Api;

internal static class ApiSetup
{
   public const string CorsPolicy = "frontend";

   private static string DevelopmentSecretFile =>
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FriendlyCashFlow", "development.key");

   public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
   {
      // A key nobody configured is made once and kept in a file, so sessions and what is stored encrypted
      // survive a restart. Development works out of the box: its file is in the profile of whoever runs it.
      services.PostConfigure<AuthOptions>(auth =>
      {
         if (auth.JwtSecret.Length > 0) return;
         var file = auth.JwtSecretFile.Length > 0 ? auth.JwtSecretFile : environment.IsDevelopment() ? DevelopmentSecretFile : null;
         if (file is not null) auth.JwtSecret = SecretFile.ReadOrCreate(file);
      });

      services.ConfigureHttpJsonOptions(options =>
      {
         options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
         options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
      });

      services.AddHttpContextAccessor();
      services.AddScoped<SessionCookie>();
      services.AddProblemDetails();
      services.AddExceptionHandler<ApiExceptionHandler>();
      services.AddApiAuthentication();
      services.AddApiRateLimiting(configuration);
      services.AddApiDocumentation();
      services.AddHostedService<OpenSeriesScheduler>();
      services.AddHostedService<AuditRetentionService>();

      services.Configure<RequestLocalizationOptions>(options =>
      {
         var cultures = Loc.SupportedCultures.Select(x => new CultureInfo(x)).ToList();
         options.DefaultRequestCulture = new RequestCulture(cultures[0]);
         options.SupportedCultures = cultures;
         options.SupportedUICultures = cultures;
         options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
      });

      // Only needed when the frontend is served from another origin; the default deployment is same-origin.
      var origins = configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
      services.AddCors(options => options.AddPolicy(CorsPolicy, policy =>
      {
         if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials().WithExposedHeaders(OperationHeaders.Id);
      }));

      services.Configure<ForwardedHeadersOptions>(options =>
         options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
      return services;
   }

   public static async Task InitializeDatabaseAsync(this WebApplication app)
   {
      if (!app.Configuration.GetValue("Database:MigrateOnStartup", true)) return;
      await using var scope = app.Services.CreateAsyncScope();
      await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
   }

   public static WebApplication UseApi(this WebApplication app)
   {
      app.UseForwardedHeaders();
      app.UseExceptionHandler();
      app.UseStatusCodePages();
      if (!app.Environment.IsDevelopment())
      {
         app.UseHsts();
         app.UseHttpsRedirection();
      }
      app.UseSecurityHeaders();
      app.UseRequestLocalization();

      // The compiled frontend, when published together with the API (wwwroot).
      app.UseDefaultFiles();
      app.UseStaticFiles();

      app.UseCors(CorsPolicy);
      app.UseAuthentication();
      app.UseCurrentUser();
      app.UseOperationContext();
      app.UseCountedAccounts();
      app.UseRateLimiter();
      app.UseAuthorization();

      app.MapOpenApi("/openapi/{documentName}.json");
      app.MapScalarApiReference("/docs", options => options.WithTitle("Friendly Cash Flow API"));
      app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();

      app.MapApiV1();
      app.MapFallbackToFile("index.html");
      return app;
   }

   private static void AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
   {
      var perMinute = configuration.GetValue("RateLimiting:PerMinute", 300);
      var authPerMinute = configuration.GetValue("RateLimiting:AuthPerMinute", 20);

      services.AddRateLimiter(options =>
      {
         options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

         // Answered like every other failure: a problem with a code, in the language of who asked.
         options.OnRejected = async (rejected, ct) =>
         {
            var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = Loc.T("Muitas tentativas em pouco tempo. Espere um minuto e tente de novo.") };
            problem.Extensions["code"] = "too_many_requests";
            rejected.HttpContext.Response.Headers.RetryAfter = "60";
            await rejected.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
               .TryWriteAsync(new ProblemDetailsContext { HttpContext = rejected.HttpContext, ProblemDetails = problem });
         };

         // Everything: per signed-in user or token, else per address.
         options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
               context.User.Identity?.IsAuthenticated == true ? $"u:{context.User.Identity.Name}" : $"ip:{context.Connection.RemoteIpAddress}",
               _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));

         // Sign-in and sign-up: much tighter and always per address, against password guessing.
         options.AddPolicy(RateLimits.Auth, context =>
            RateLimitPartition.GetFixedWindowLimiter(
               $"auth:{context.Connection.RemoteIpAddress}",
               _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
      });
   }
}

internal static class RateLimits
{
   public const string Auth = "auth";
}
