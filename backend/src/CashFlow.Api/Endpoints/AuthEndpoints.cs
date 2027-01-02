using CashFlow.Application.Abstractions;
using CashFlow.Application.Identity;
using CashFlow.Application.Workspaces;
using Microsoft.Extensions.Options;

namespace CashFlow.Api.Endpoints;

public sealed record RegisterRequest(string Name, string Email, string Password, string? Invite = null);
public sealed record LoginRequest(string Email, string Password);
public sealed record InvitationRequest(string Token);
public sealed record UpdateProfileRequest(string Name);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SessionResponse(string AccessToken, DateTime ExpiresAt, MeDto User);

/// <param name="AllowRegistration">Whether this installation takes new accounts.</param>
public sealed record AuthOptionsResponse(bool AllowRegistration);

internal static class AuthEndpoints
{
   public static void MapAuth(this RouteGroupBuilder api)
   {
      // The strict limit is for passwords only: the session is renewed on every page load.
      var auth = api.MapGroup("/auth").WithTags("Auth");

      auth.MapGet("/options", (IOptions<AuthOptions> options) => new AuthOptionsResponse(options.Value.AllowRegistration))
         .WithSummary("Public settings of the sign-in screen");

      auth.MapPost("/register", async (RegisterRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new RegisterCommand(body.Name, body.Email, body.Password, body.Invite), ct)))
         .RequireRateLimiting(RateLimits.Auth)
         .WithSummary("Create an account with a workspace, and sign in")
         .WithDescription("With `invite`, the token of an invitation to the same e-mail, the person joins its workspace instead of getting a new one, even with the registration closed.");

      auth.MapPost("/login", async (LoginRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new LoginCommand(body.Email, body.Password), ct)))
         .RequireRateLimiting(RateLimits.Auth)
         .WithSummary("Sign in with e-mail and password");

      auth.MapPost("/invite", (InvitationRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ReadInvitationQuery(body.Token), ct))
         .WithSummary("Read an invitation: who sent it, to which e-mail, the workspace and the role");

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
         .WithSummary("Current user, workspace and permissions");

      me.MapPut("", (UpdateProfileRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UpdateProfileCommand(body.Name), ct))
         .WithSummary("Change the display name");

      me.MapPost("/password", (ChangePasswordRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangePasswordCommand(body.CurrentPassword, body.NewPassword), ct))
         .WithSummary("Change the password and end the other sessions");

      me.MapPost("/invite", async (InvitationRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new AcceptInvitationCommand(body.Token), ct)))
         .WithSummary("Accept an invitation and switch to its workspace");

      me.MapPost("/workspace/{workspaceId}", async (string workspaceId, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new SwitchWorkspaceCommand(workspaceId), ct)))
         .WithSummary("Switch the session to another workspace");
   }
}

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
