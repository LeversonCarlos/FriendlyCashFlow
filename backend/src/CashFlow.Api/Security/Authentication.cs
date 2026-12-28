using System.Security.Claims;
using System.Text.Encodings.Web;
using CashFlow.Application.Abstractions;
using CashFlow.Application.ApiTokens;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using CashFlow.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CashFlow.Api.Security;

internal static class AuthSchemes
{
   /// <summary>Picks one of the two below by looking at the bearer token.</summary>
   public const string Bearer = "Bearer";
   public const string Session = "Session";
   public const string ApiToken = "ApiToken";
}

internal static class AuthenticationSetup
{
   public static void AddApiAuthentication(this IServiceCollection services)
   {
      services.AddAuthentication(AuthSchemes.Bearer)
         .AddPolicyScheme(AuthSchemes.Bearer, null, options => options.ForwardDefaultSelector = context =>
            BearerToken(context.Request)?.StartsWith(ApiToken.SecretPrefix, StringComparison.Ordinal) == true ? AuthSchemes.ApiToken : AuthSchemes.Session)
         .AddJwtBearer(AuthSchemes.Session)
         .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(AuthSchemes.ApiToken, null);

      services.AddOptions<JwtBearerOptions>(AuthSchemes.Session).Configure<IOptions<AuthOptions>>((jwt, auth) =>
      {
         jwt.MapInboundClaims = false;
         jwt.TokenValidationParameters = new TokenValidationParameters
         {
            ValidIssuer = auth.Value.Issuer,
            ValidAudience = auth.Value.Audience,
            IssuerSigningKey = JwtAccessTokenIssuer.SigningKey(auth.Value),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = SessionClaims.UserId
         };
      });
      services.AddAuthorization();
   }

   public static string? BearerToken(HttpRequest request)
   {
      var header = request.Headers.Authorization.ToString();
      return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
   }

   /// <summary>
   /// Turns the authenticated principal into the <see cref="ICurrentUser"/> the application works with.
   /// The role of a session is read from the database on every request, so removing someone from a
   /// workspace takes effect immediately instead of when their token expires.
   /// </summary>
   public static void UseCurrentUser(this WebApplication app) => app.Use(async (context, next) =>
   {
      if (context.User.Identity?.IsAuthenticated == true)
      {
         var current = context.RequestServices.GetRequiredService<CurrentUser>();
         if (context.Items[ApiTokenAuthenticationHandler.IdentityItem] is ApiTokenIdentity token)
            current.SignInWithToken(token.UserId, token.UserName, token.ResourceId, token.Role, token.TokenId, token.TokenName);
         else
            await SignInSessionAsync(context, current);
      }
      await next(context);
   });

   private static async Task SignInSessionAsync(HttpContext context, CurrentUser current)
   {
      var userId = context.User.FindFirstValue(SessionClaims.UserId);
      var workspace = context.User.FindFirstValue(SessionClaims.Workspace);
      if (userId is null || workspace is null) return;

      var db = context.RequestServices.GetRequiredService<IAppDbContext>();
      var role = await db.WorkspaceMembers.AsNoTracking()
         .Where(x => x.UserID == userId && x.ResourceID == workspace)
         .Select(x => (short?)x.Role)
         .FirstOrDefaultAsync(context.RequestAborted);
      if (role is null) return;

      current.SignIn(userId, context.User.FindFirstValue(SessionClaims.UserName) ?? string.Empty, workspace, (WorkspaceRole)role.Value);
   }
}

/// <summary>Authenticates requests that carry a personal access token (<c>Authorization: Bearer fcf_…</c>).</summary>
internal sealed class ApiTokenAuthenticationHandler(
   IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, ApiTokenAuthenticator authenticator)
   : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
   public const string IdentityItem = "fcf.api-token";

   protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
   {
      var secret = AuthenticationSetup.BearerToken(Request);
      if (secret is null) return AuthenticateResult.NoResult();

      var identity = await authenticator.AuthenticateAsync(secret, Context.RequestAborted);
      if (identity is null) return AuthenticateResult.Fail("Invalid, expired or revoked API token.");

      Context.Items[IdentityItem] = identity;
      var claims = new ClaimsIdentity(
         [new Claim(SessionClaims.UserId, $"token:{identity.TokenId}"), new Claim(SessionClaims.Workspace, identity.ResourceId)],
         Scheme.Name, SessionClaims.UserId, null);
      return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(claims), Scheme.Name));
   }
}
