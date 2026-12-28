using System.Net;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Identity;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;
using CashFlow.IntegrationTests.Support;

namespace CashFlow.IntegrationTests;

[Collection(ApiCollection.Name)]
public class TenancyTests(ApiFactory api)
{
   private static readonly DateOnly Day = new(2026, 3, 10);

   [Fact]
   public async Task What_belongs_to_a_workspace_does_not_exist_for_the_others()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var account = await ana.Account("Conta da Ana");
      var entry = await ana.Expense(account.Id, 80m, Day, "Segredo da Ana");

      Assert.DoesNotContain(await bruno.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);
      Assert.Equal(0, (await bruno.Get<EntrySearchResult>("entries?text=Segredo")).Total);
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Get, $"entries/{entry.Id}");
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Delete, $"entries/{entry.Id}");
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Post, $"entries/{entry.Id}/pay");
      await bruno.Fail(HttpStatusCode.NotFound, HttpMethod.Delete, $"accounts/{account.Id}");

      // Not even by pointing his own entry at her account.
      var brunoAccount = await bruno.Account("Conta do Bruno");
      var problem = await bruno.Fail(HttpStatusCode.BadRequest, HttpMethod.Post, "entries",
         new EntryInput(EntryType.Expense, "Intruso", 1m, Day, account.Id));
      Assert.Contains("accountId", problem.Errors!.Keys);
      Assert.Equal(-80m, (await ana.Month(Day)).ProjectedBalance);
      Assert.Equal(0m, (await bruno.Month(Day, brunoAccount.Id)).ProjectedBalance);
   }

   [Fact]
   public async Task A_viewer_reads_an_editor_writes_and_only_owners_manage_people()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      var account = await ana.Account("Conta da casa");
      await ana.Post<MemberDto>("workspace/members", new AddMemberRequest(bruno.Email, WorkspaceRole.Viewer));

      // Bruno now has two workspaces and moves to Ana's.
      bruno.Open(await bruno.Post<SessionResponse>($"me/workspace/{ana.User.Workspace.Id}"));
      Assert.Equal(WorkspaceRole.Viewer, bruno.User.Workspace.Role);
      Assert.Contains(await bruno.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Mercado", 10m, Day, account.Id));

      await ana.Call(HttpMethod.Put, $"workspace/members/{bruno.User.UserId}", new ChangeRoleRequest(WorkspaceRole.Editor));
      await bruno.Expense(account.Id, 10m, Day); // effective at once, with the token he already had
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "workspace/members", new AddMemberRequest("x@example.com", WorkspaceRole.Viewer));
      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "workspace/audit");

      await ana.Call(HttpMethod.Delete, $"workspace/members/{bruno.User.UserId}");
      await bruno.Fail(HttpStatusCode.Unauthorized, HttpMethod.Get, "accounts");
   }

   [Fact]
   public async Task A_workspace_never_stays_without_an_owner()
   {
      var ana = await api.RegisterAsync();
      await ana.Fail(HttpStatusCode.Conflict, HttpMethod.Delete, $"workspace/members/{ana.User.UserId}");
      await ana.Fail(HttpStatusCode.Conflict, HttpMethod.Put, $"workspace/members/{ana.User.UserId}", new ChangeRoleRequest(WorkspaceRole.Editor));
   }

   [Fact]
   public async Task A_second_workspace_starts_empty_and_separate()
   {
      var ana = await api.RegisterAsync();
      var home = ana.User.Workspace.Id;
      var account = await ana.Account("Conta pessoal");

      ana.Open(await ana.Post<SessionResponse>("workspace", new WorkspaceRequest("Loja")));
      Assert.Equal("Loja", ana.User.Workspace.Name);
      Assert.Equal(2, ana.User.Workspaces.Count);
      Assert.DoesNotContain(await ana.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);

      ana.Open(await ana.Post<SessionResponse>($"me/workspace/{home}"));
      Assert.Contains(await ana.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);
   }

   [Fact]
   public async Task A_workspace_is_kept_in_one_currency_which_its_owner_chooses()
   {
      // It starts in the currency of the language the person signed up in.
      var ana = await api.RegisterAsync();
      Assert.Equal("BRL", ana.User.Workspace.Currency);
      var sam = api.Anonymous();
      sam.Speak("en-US");
      await sam.RegisterAsync("Sam", $"{Guid.NewGuid():N}@example.com", ApiSession.DefaultPassword);
      Assert.Equal("USD", sam.User.Workspace.Currency);

      // Another workspace can be created in another currency, and the name can change without touching it.
      ana.Open(await ana.Post<SessionResponse>("workspace", new WorkspaceRequest("Casa em Lisboa", "eur")));
      Assert.Equal("EUR", ana.User.Workspace.Currency);
      await ana.Call(HttpMethod.Put, "workspace", new WorkspaceRequest("Casa de Lisboa"));
      await ana.Call(HttpMethod.Put, "workspace", new WorkspaceRequest("Casa de Lisboa", "GBP"));
      var me = await ana.Get<MeDto>("me");
      Assert.Equal(("Casa de Lisboa", "GBP"), (me.Workspace.Name, me.Workspace.Currency));
      Assert.Contains(me.Workspaces, x => x.Currency == "BRL");

      var problem = await ana.Fail(HttpStatusCode.BadRequest, HttpMethod.Put, "workspace", new WorkspaceRequest("Casa de Lisboa", "euro"));
      Assert.Contains("currency", problem.Errors!.Keys);
   }

   [Fact]
   public async Task The_audit_trail_tells_who_did_what()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta auditada");
      await ana.Expense(account.Id, 12.5m, Day, "Padaria");

      var audit = await ana.Get<Paged<AuditDto>>("workspace/audit");
      Assert.Equal("entry.create", audit.Items[0].Action);
      Assert.Equal("user", audit.Items[0].Actor);
      Assert.Equal("Ana", audit.Items[0].ActorName);
      Assert.Contains("Padaria", audit.Items[0].Summary);
      Assert.Contains(audit.Items, x => x.Action == "account.create");
   }
}

[Collection(ApiCollection.Name)]
public class ApiTokenTests(ApiFactory api)
{
   private static readonly DateOnly Day = new(2026, 4, 5);

   [Fact]
   public async Task A_read_only_token_reads_and_nothing_else()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta");
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Painel"));
      Assert.StartsWith("fcf_", created.Secret);

      var agent = api.Anonymous();
      agent.UseToken(created.Secret);
      var me = await agent.Get<MeDto>("me");
      Assert.Equal("apiToken", me.Actor);
      Assert.False(me.CanWrite);
      Assert.Contains(await agent.Get<List<AccountDto>>("accounts"), x => x.Id == account.Id);
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "entries", new EntryInput(EntryType.Expense, "Mercado", 10m, Day, account.Id));
   }

   [Fact]
   public async Task A_write_token_records_entries_but_never_manages_the_account()
   {
      var ana = await api.RegisterAsync("Ana");
      var account = await ana.Account("Conta");
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Agente", CanWrite: true, ExpiresInDays: 30));

      var agent = api.Anonymous();
      agent.UseToken(created.Secret);
      var entry = await agent.Expense(account.Id, 42m, Day, "Lançado pelo agente");
      Assert.Equal(42m, entry.Value);

      // Reserved to a person signed in with a password, whatever the scope of the token.
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "tokens", new CreateApiTokenRequest("Outro", CanWrite: true));
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "tokens");
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "me/password", new ChangePasswordRequest(ApiSession.DefaultPassword, "Qualquer#2027"));
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "workspace/members", new AddMemberRequest("x@example.com", WorkspaceRole.Owner));
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Get, "workspace/members");
      await agent.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "import/entries", "CategoryText\n");

      var audit = await ana.Get<Paged<AuditDto>>("workspace/audit");
      var record = audit.Items.First(x => x.Action == "entry.create");
      Assert.Equal("apiToken", record.Actor);
      Assert.Equal("Agente", record.ActorName);
   }

   [Fact]
   public async Task A_revoked_or_unknown_token_is_refused()
   {
      var ana = await api.RegisterAsync();
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Temporário"));
      var agent = api.Anonymous();
      agent.UseToken(created.Secret);
      await agent.Get<MeDto>("me");

      await ana.Call(HttpMethod.Delete, $"tokens/{created.Token.Id}");
      await agent.Fail(HttpStatusCode.Unauthorized, HttpMethod.Get, "me");
      Assert.Empty(await ana.Get<List<ApiTokenDto>>("tokens"));

      agent.UseToken("fcf_" + new string('x', 43));
      await agent.Fail(HttpStatusCode.Unauthorized, HttpMethod.Get, "me");
   }

   [Fact]
   public async Task The_secret_is_shown_once_and_stored_only_as_a_hash()
   {
      var ana = await api.RegisterAsync();
      var created = await ana.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Guardado"));

      var stored = await api.QueryScalarAsync<string>($"SELECT TokenHash FROM ApiTokens WHERE ApiTokenID = {created.Token.Id}");
      Assert.NotEqual(created.Secret, stored);
      Assert.Equal(64, stored.Length);
      Assert.Equal(created.Secret[..12], (await ana.Get<List<ApiTokenDto>>("tokens")).Single().Prefix);
   }

   [Fact]
   public async Task A_viewer_can_only_issue_read_only_tokens()
   {
      var ana = await api.RegisterAsync("Ana");
      var bruno = await api.RegisterAsync("Bruno");
      await ana.Post<MemberDto>("workspace/members", new AddMemberRequest(bruno.Email, WorkspaceRole.Viewer));
      bruno.Open(await bruno.Post<SessionResponse>($"me/workspace/{ana.User.Workspace.Id}"));

      await bruno.Fail(HttpStatusCode.Forbidden, HttpMethod.Post, "tokens", new CreateApiTokenRequest("Escrita", CanWrite: true));
      await bruno.Post<ApiTokenCreatedDto>("tokens", new CreateApiTokenRequest("Leitura"));
   }
}
