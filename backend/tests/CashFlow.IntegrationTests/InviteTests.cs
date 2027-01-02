using System.Net;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Common;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class InviteTests(ApiFactory api)
{
   private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

   private Task Expire(InviteDto invite) =>
      api.ExecuteAsync($"UPDATE WorkspaceInvites SET ExpiresAt = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE WorkspaceInviteID = {invite.Id}");

   private static Task<Problem> Refused(ApiSession person, string token) =>
      person.Fail(HttpStatusCode.Gone, HttpMethod.Post, "auth/invite", new InvitationRequest(token));

   [Fact]
   public async Task A_new_person_signs_up_straight_into_the_workspace_that_invited_them()
   {
      var ana = await api.RegisterAsync("Ana");
      await ana.Call(HttpMethod.Put, "workspace", new WorkspaceRequest("Casa"));
      var account = await ana.Account("Conta da casa");
      var email = NewEmail();
      var invite = await ana.Invite(email.ToUpperInvariant());

      var bia = api.Anonymous();
      var invitation = await bia.Post<InvitationDto>("auth/invite", new InvitationRequest(invite.Token!));
      Assert.Equal(new InvitationDto("Casa", "Ana", WorkspaceRole.Editor, email, false), invitation);

      await bia.RegisterAsync("Bia", email, ApiSession.DefaultPassword, invite.Token);
      Assert.Equal(("Casa", WorkspaceRole.Editor), (bia.User.Workspace.Name, bia.User.Workspace.Role));
      Assert.Single(bia.User.Workspaces);
      Assert.Contains(await bia.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);

      Assert.Empty(await ana.Get<List<InviteDto>>("workspace/invites"));
      Assert.Contains(await ana.Get<List<MemberDto>>("workspace/members"), x => x.Email == bia.Email && x.Role == WorkspaceRole.Editor);
      var record = (await ana.Get<Paged<AuditDto>>("workspace/audit")).Items[0];
      Assert.Equal(("member.join", "Bia"), (record.Action, record.ActorName));
   }

   [Fact]
   public async Task A_person_with_an_account_joins_and_keeps_their_own_workspace()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var own = bruno.User.Workspace.Id;

      var token = (await ana.Invite(bruno.Email, WorkspaceRole.Viewer)).Token!;
      Assert.True((await bruno.Post<InvitationDto>("auth/invite", new InvitationRequest(token))).HasAccount);
      await bruno.Accept(token);
      Assert.Equal((ana.User.Workspace.Id, WorkspaceRole.Viewer), (bruno.User.Workspace.Id, bruno.User.Workspace.Role));
      Assert.Contains(bruno.User.Workspaces, x => x.Id == own && x.Role == WorkspaceRole.Owner);

      await bruno.LoginAsync(bruno.Email, ApiSession.DefaultPassword);
      Assert.Equal(ana.User.Workspace.Id, bruno.User.Workspace.Id);
   }

   [Fact]
   public async Task An_invitation_works_only_for_its_own_email()
   {
      var ana = await api.RegisterAsync("Ana");
      var (jose, maria) = (NewEmail(), await api.RegisterAsync("Maria"));
      var token = (await ana.Invite(jose)).Token!;

      await maria.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "me/invite", new InvitationRequest(token));
      await api.Anonymous().Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "auth/register",
         new RegisterRequest("Maria", NewEmail(), ApiSession.DefaultPassword, token));
      Assert.Single(await ana.Get<List<MemberDto>>("workspace/members"));

      await api.Anonymous().RegisterAsync("José", jose, ApiSession.DefaultPassword, token);
      Assert.Contains(await ana.Get<List<MemberDto>>("workspace/members"), x => x.Email == jose);
   }

   [Fact]
   public async Task An_invitation_works_once()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var token = (await ana.Invite(bruno.Email)).Token!;

      var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
      {
         using var response = await bruno.Send(HttpMethod.Post, "me/invite", new InvitationRequest(token));
         return response.StatusCode;
      }));

      Assert.Single(answers, HttpStatusCode.OK);
      Assert.Equal(2, (await ana.Get<List<MemberDto>>("workspace/members")).Count);
      await Refused(api.Anonymous(), token);
   }

   [Fact]
   public async Task An_email_has_one_invitation_at_a_time_and_none_once_inside()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var first = await ana.Invite(bruno.Email, WorkspaceRole.Viewer);
      await ana.Fail(HttpStatusCode.Conflict, HttpMethod.Post, "workspace/invites", new InviteRequest(bruno.Email, WorkspaceRole.Editor));

      await Expire(first);
      var second = await ana.Invite(bruno.Email);
      Assert.Equal(second.Id, Assert.Single(await ana.Get<List<InviteDto>>("workspace/invites")).Id);

      await bruno.Accept(second.Token!);
      await ana.Fail(HttpStatusCode.Conflict, HttpMethod.Post, "workspace/invites", new InviteRequest(bruno.Email, WorkspaceRole.Viewer));
   }

   [Fact]
   public async Task The_link_can_be_copied_again_until_the_invitation_is_removed()
   {
      var ana = await api.RegisterAsync("Ana");
      var email = NewEmail();
      var invite = await ana.Invite(email);
      var listed = Assert.Single(await ana.Get<List<InviteDto>>("workspace/invites"));
      Assert.Equal((email, invite.Token, false), (listed.Email, listed.Token, listed.Expired));
      Assert.Equal(7, (listed.ExpiresAt - listed.CreatedAt).TotalDays);

      var stored = await api.QueryScalarAsync<string>($"SELECT CONCAT(TokenHash, TokenCipher) FROM WorkspaceInvites WHERE WorkspaceInviteID = {invite.Id}");
      Assert.DoesNotContain(invite.Token!, stored);

      await ana.Call(HttpMethod.Delete, $"workspace/invites/{invite.Id}");
      Assert.Empty(await ana.Get<List<InviteDto>>("workspace/invites"));
      await Refused(api.Anonymous(), invite.Token!);
      await api.Anonymous().Fail(HttpStatusCode.Gone, HttpMethod.Post, "auth/register",
         new RegisterRequest("Bia", email, ApiSession.DefaultPassword, invite.Token));
   }

   [Fact]
   public async Task An_expired_invitation_stays_on_the_list_without_its_link()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var invite = await ana.Invite(bruno.Email);
      await Expire(invite);

      var listed = Assert.Single(await ana.Get<List<InviteDto>>("workspace/invites"));
      Assert.Equal((true, null), (listed.Expired, listed.Token));
      await Refused(bruno, invite.Token!);
      await bruno.Fail(HttpStatusCode.Gone, HttpMethod.Post, "me/invite", new InvitationRequest(invite.Token!));
   }

   [Fact]
   public async Task A_failed_attempt_does_not_spend_the_invitation()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var token = (await ana.Invite(bruno.Email)).Token!;

      await ana.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "me/invite", new InvitationRequest(token));
      await api.Anonymous().Fail(HttpStatusCode.Conflict, HttpMethod.Post, "auth/register",
         new RegisterRequest("Bruno", bruno.Email, ApiSession.DefaultPassword, token));

      await bruno.Accept(token);
   }

   [Fact]
   public async Task An_invitation_opens_an_installation_closed_to_new_accounts()
   {
      await using var closed = api.WithWebHostBuilder(host => host.UseSetting("Auth:AllowRegistration", "false"));
      var ana = await api.RegisterAsync("Ana");
      var email = NewEmail();
      var invite = await ana.Invite(email);
      var bia = new ApiSession(closed.CreateClient());

      await bia.Fail(HttpStatusCode.Gone, HttpMethod.Post, "auth/register", new RegisterRequest("Bia", NewEmail(), ApiSession.DefaultPassword, "inventado"));
      await bia.RegisterAsync("Bia", email, ApiSession.DefaultPassword, invite.Token);
      Assert.Equal(ana.User.Workspace.Id, bia.User.Workspace.Id);
   }

   [Fact]
   public async Task The_invitations_of_an_owner_end_with_their_ownership()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      await bruno.Accept((await ana.Invite(bruno.Email, WorkspaceRole.Owner)).Token!);
      var kept = (await ana.Invite(NewEmail())).Token!;

      var first = (await bruno.Invite(NewEmail(), WorkspaceRole.Owner)).Token!;
      await ana.Call(HttpMethod.Put, $"workspace/members/{bruno.User.UserId}", new ChangeRoleRequest(WorkspaceRole.Editor));
      await Refused(bruno, first);

      await ana.Call(HttpMethod.Put, $"workspace/members/{bruno.User.UserId}", new ChangeRoleRequest(WorkspaceRole.Owner));
      var second = (await bruno.Invite(NewEmail(), WorkspaceRole.Owner)).Token!;
      await ana.Call(HttpMethod.Delete, $"workspace/members/{bruno.User.UserId}");
      await Refused(api.Anonymous(), second);

      Assert.Equal(kept, Assert.Single(await ana.Get<List<InviteDto>>("workspace/invites")).Token);
   }

   [Fact]
   public async Task Only_owners_invite_and_never_through_a_token()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var invite = await ana.Invite(NewEmail());
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Delete, $"workspace/invites/{invite.Id}");

      await bruno.Accept((await ana.Invite(bruno.Email)).Token!);
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "workspace/invites");
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "workspace/invites", new InviteRequest(NewEmail(), WorkspaceRole.Viewer));
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Delete, $"workspace/invites/{invite.Id}");

      var agent = api.Anonymous();
      agent.UseToken((await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Agente", CanWrite: true))).Secret);
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "workspace/invites");
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "workspace/invites", new InviteRequest(NewEmail(), WorkspaceRole.Viewer));
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "me/invite", new InvitationRequest(invite.Token!));
   }

   [Fact]
   public async Task An_invitation_needs_an_email_and_a_real_role()
   {
      var ana = await api.RegisterAsync("Ana");
      Assert.Contains("email", (await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "workspace/invites", new InviteRequest("jose", WorkspaceRole.Viewer))).Errors!.Keys);
      Assert.Contains("role", (await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "workspace/invites", new InviteRequest(NewEmail(), WorkspaceRole.None))).Errors!.Keys);
   }
}
