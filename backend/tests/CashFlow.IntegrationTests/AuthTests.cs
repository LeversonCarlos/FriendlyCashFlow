using System.Net;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.Categories;
using CashFlow.Application.Identity;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthTests(ApiFactory api)
{
   [Fact]
   public async Task Signing_up_gives_a_workspace_ready_to_use()
   {
      var ana = await api.RegisterAsync("Ana");

      var me = await ana.Get<MeDto>("me");
      Assert.Equal("Ana", me.Name);
      Assert.Equal("user", me.Actor);
      Assert.Equal(WorkspaceRole.Owner, me.Workspace.Role);
      Assert.Single(me.Workspaces);

      Assert.Equal(2, (await ana.Get<List<AccountDto>>("accounts")).Count);
      Assert.Contains(await ana.Get<List<CategoryDto>>("categories"), x => x.HierarchyText == "Moradia / Energia");
   }

   [Fact]
   public async Task An_installation_can_stop_taking_new_accounts_and_says_so_before_anyone_signs_in()
   {
      Assert.True((await api.Anonymous().Get<AuthOptionsResponse>("auth/options")).AllowRegistration);
      var ana = await api.RegisterAsync("Ana");

      await using var closed = api.WithWebHostBuilder(host => host.UseSetting("Auth:AllowRegistration", "false"));
      var visitor = new ApiSession(closed.CreateClient());
      Assert.False((await visitor.Get<AuthOptionsResponse>("auth/options")).AllowRegistration);
      await visitor.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "auth/register",
         new RegisterRequest("Bia", $"{Guid.NewGuid():N}@example.com", ApiSession.DefaultPassword));

      // Who already has an account keeps coming in.
      await visitor.LoginAsync(ana.Email, ApiSession.DefaultPassword);
      Assert.Equal("Ana", (await visitor.Get<MeDto>("me")).Name);
   }

   [Fact]
   public async Task The_same_email_cannot_sign_up_twice()
   {
      var ana = await api.RegisterAsync();
      var problem = await api.Anonymous().Fail(HttpStatusCode.Conflict, HttpMethod.Post, "auth/register",
         new RegisterRequest("Outra", ana.Email.ToUpperInvariant(), ApiSession.DefaultPassword));
      Assert.Equal("conflict", problem.Code);
   }

   [Fact]
   public async Task A_short_password_is_refused_with_the_field_that_failed()
   {
      var problem = await api.Anonymous().Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "auth/register",
         new RegisterRequest("Ana", $"{Guid.NewGuid():N}@example.com", "curta"));
      Assert.Equal("validation", problem.Code);
      Assert.Contains("password", problem.Errors!.Keys);
   }

   [Fact]
   public async Task A_wrong_password_and_an_unknown_email_get_the_same_answer()
   {
      var ana = await api.RegisterAsync();
      var wrongPassword = await api.Anonymous().Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/login", new LoginRequest(ana.Email, "errada-errada"));
      var unknownEmail = await api.Anonymous().Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/login", new LoginRequest("ninguem@example.com", "errada-errada"));
      Assert.Equal(wrongPassword.Title, unknownEmail.Title);
   }

   [Fact]
   public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_one()
   {
      var ana = await api.RegisterAsync();
      var attacker = api.Anonymous();
      for (var attempt = 0; attempt < 5; attempt++)
         await attacker.Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/login", new LoginRequest(ana.Email, $"tentativa-{attempt}"));

      var problem = await attacker.Fail(HttpStatusCode.Locked, HttpMethod.Post, "auth/login", new LoginRequest(ana.Email, ApiSession.DefaultPassword));
      Assert.Equal("locked", problem.Code);
   }

   [Fact]
   public async Task The_refresh_cookie_renews_the_session_and_works_only_once()
   {
      var ana = await api.RegisterAsync();
      var browser = api.CreateClient(new() { HandleCookies = false });

      // Sign in by hand to see the cookies the browser would keep.
      using var login = await Send(browser, "auth/login", null, new LoginRequest(ana.Email, ApiSession.DefaultPassword));
      var firstCookie = RefreshCookie(login);
      Assert.Contains("httponly", login.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
      Assert.Contains("samesite=strict", login.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);

      using var refreshed = await Send(browser, "auth/refresh", firstCookie);
      Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
      var secondCookie = RefreshCookie(refreshed);
      Assert.NotEqual(firstCookie, secondCookie);

      // Presenting the first one again looks like theft: it fails, and takes the whole session down with it.
      using var replayed = await Send(browser, "auth/refresh", firstCookie);
      Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
      using var afterReplay = await Send(browser, "auth/refresh", secondCookie);
      Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
   }

   [Fact]
   public async Task Signing_out_ends_the_session()
   {
      var ana = await api.RegisterAsync();
      await ana.Call(HttpMethod.Post, "auth/logout");
      await ana.Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/refresh");
   }

   [Fact]
   public async Task Changing_the_password_requires_the_current_one_and_replaces_it()
   {
      var ana = await api.RegisterAsync();
      var problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "me/password", new ChangePasswordRequest("nao-e-essa", "NovaSenha#2027"));
      Assert.Contains("currentPassword", problem.Errors!.Keys);

      await ana.Call(HttpMethod.Post, "me/password", new ChangePasswordRequest(ApiSession.DefaultPassword, "NovaSenha#2027"));
      await api.Anonymous().Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/login", new LoginRequest(ana.Email, ApiSession.DefaultPassword));
      await api.Anonymous().LoginAsync(ana.Email, "NovaSenha#2027");

      // The session that was open on another device no longer renews.
      await ana.Fail(HttpStatusCode.Unauthorized, HttpMethod.Post, "auth/refresh");
   }

   [Fact]
   public async Task Without_a_token_the_api_answers_401_as_problem_details()
   {
      var problem = await api.Anonymous().Fail(HttpStatusCode.Unauthorized, HttpMethod.Get, "accounts");
      Assert.NotNull(problem.Title);
   }

   [Fact]
   public async Task A_forged_token_is_refused()
   {
      var stranger = api.Anonymous();
      stranger.UseToken("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJhZG1pbiJ9.c2lnbmF0dXJl");
      await stranger.Fail(HttpStatusCode.Unauthorized, HttpMethod.Get, "accounts");
   }

   [Fact]
   public async Task Messages_follow_the_language_asked_by_the_client()
   {
      var ana = await api.RegisterAsync();
      Assert.Equal("Conta: registro não encontrado.", (await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Delete, "accounts/999999999")).Title);

      ana.Speak("en-US");
      Assert.Equal("Account: record not found.", (await ana.Fail(HttpStatusCode.NotFound, HttpMethod.Delete, "accounts/999999999")).Title);
   }

   [Fact]
   public async Task Responses_carry_the_security_headers()
   {
      using var response = await api.Anonymous().Send(HttpMethod.Get, "accounts");
      Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
      Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
      Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
      Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
   }

   private static Task<HttpResponseMessage> Send(HttpClient client, string url, string? cookie, object? body = null)
   {
      var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/" + url);
      if (cookie is not null) request.Headers.Add("Cookie", cookie);
      if (body is not null) request.Content = System.Net.Http.Json.JsonContent.Create(body, body.GetType(), options: ApiSession.Json);
      return client.SendAsync(request);
   }

   private static string RefreshCookie(HttpResponseMessage response) =>
      response.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("fcf_refresh=")).Split(';')[0];
}
