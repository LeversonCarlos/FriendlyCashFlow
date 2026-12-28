using CashFlow.Application.Abstractions;
using CashFlow.Application.Identity;
using CashFlow.Application.Workspaces;
using Microsoft.Extensions.Options;

namespace CashFlow.Api.Endpoints;

public sealed record RegisterRequest(string Name, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record UpdateProfileRequest(string Name);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>An open session. <c>AccessToken</c> is the bearer token for the next requests; the page keeps it in memory only.</summary>
public sealed record SessionResponse(string AccessToken, DateTime ExpiresAt, MeDto User);

/// <param name="AllowRegistration">Whether this installation takes new accounts.</param>
public sealed record AuthOptionsResponse(bool AllowRegistration);

internal static class AuthEndpoints
{
   public static void MapAuth(this RouteGroupBuilder api)
   {
      // The tight limit is for what takes a password. Renewing a session happens at every page load and
      // needs a cookie nobody can guess, so it stays under the general limit.
      var auth = api.MapGroup("/auth").WithTags("Auth");

      auth.MapGet("/options", (IOptions<AuthOptions> options) => new AuthOptionsResponse(options.Value.AllowRegistration))
         .WithSummary("What the sign-in screen needs to know before anyone signs in");

      auth.MapPost("/register", async (RegisterRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new RegisterCommand(body.Name, body.Email, body.Password), ct)))
         .RequireRateLimiting(RateLimits.Auth)
         .WithSummary("Create an account, with a workspace ready to use, and sign in");

      auth.MapPost("/login", async (LoginRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new LoginCommand(body.Email, body.Password), ct)))
         .RequireRateLimiting(RateLimits.Auth)
         .WithSummary("Sign in with e-mail and password");

      auth.MapPost("/refresh", async (IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new RefreshSessionCommand(cookie.Read()), ct)))
         .WithSummary("Renew the session using the refresh cookie");

      auth.MapPost("/logout", async (IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
         {
            await dispatcher.Send(new LogoutCommand(cookie.Read()), ct);
            cookie.Clear();
            return Results.NoContent();
         })
         .WithSummary("End the session");
   }

   public static void MapProfile(this RouteGroupBuilder api)
   {
      var me = api.MapGroup("/me").WithTags("Auth");

      me.MapGet("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new GetMeQuery(), ct))
         .WithSummary("Who is calling, on which workspace and with which permissions");

      me.MapPut("", (UpdateProfileRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UpdateProfileCommand(body.Name), ct))
         .WithSummary("Change the display name");

      me.MapPost("/password", (ChangePasswordRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangePasswordCommand(body.CurrentPassword, body.NewPassword), ct))
         .WithSummary("Change the password and end the other sessions");

      me.MapPost("/workspace/{workspaceId}", async (string workspaceId, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new SwitchWorkspaceCommand(workspaceId), ct)))
         .WithSummary("Switch the session to another workspace");
   }
}

/// <summary>
/// Keeps the refresh token out of reach of scripts: it travels only in an HttpOnly, SameSite=Strict
/// cookie restricted to the authentication routes. The page holds just the short-lived access token.
/// </summary>
internal sealed class SessionCookie(IHttpContextAccessor accessor, IOptions<AuthOptions> options)
{
   private const string Name = "fcf_refresh";
   private const string Path = "/api/v1/auth";

   private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("No request in progress.");

   public string Read() => Context.Request.Cookies[Name] ?? string.Empty;

   public SessionResponse Open(AuthResult session)
   {
      Context.Response.Cookies.Append(Name, session.RefreshToken, Options(DateTimeOffset.UtcNow.AddDays(options.Value.RefreshTokenDays)));
      return new SessionResponse(session.AccessToken, session.ExpiresAt, session.User);
   }

   public void Clear() => Context.Response.Cookies.Delete(Name, Options(null));

   private CookieOptions Options(DateTimeOffset? expires) => new()
   {
      HttpOnly = true,
      Secure = Context.Request.IsHttps,
      SameSite = SameSiteMode.Strict,
      Path = Path,
      Expires = expires,
      IsEssential = true
   };
}
