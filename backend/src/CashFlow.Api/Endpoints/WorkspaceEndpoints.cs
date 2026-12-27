using CashFlow.Application.Abstractions;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;

namespace CashFlow.Api.Endpoints;

public sealed record WorkspaceRequest(string Name);
public sealed record AddMemberRequest(string Email, WorkspaceRole Role);
public sealed record ChangeRoleRequest(WorkspaceRole Role);
public sealed record CreateApiTokenRequest(string Name, bool CanWrite = false, int? ExpiresInDays = null);

internal static class WorkspaceEndpoints
{
   public static void MapWorkspaces(this RouteGroupBuilder api)
   {
      var workspace = api.MapGroup("/workspace").WithTags("Workspace");

      workspace.MapPost("", async (WorkspaceRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new CreateWorkspaceCommand(body.Name), ct)))
         .WithSummary("Create another workspace and switch to it");

      workspace.MapPut("", (WorkspaceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new RenameWorkspaceCommand(body.Name), ct))
         .WithSummary("Rename the current workspace");

      workspace.MapGet("/members", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new ListMembersQuery(), ct))
         .WithSummary("People who share the current workspace");

      workspace.MapPost("/members", (AddMemberRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new AddMemberCommand(body.Email, body.Role), ct))
         .WithSummary("Give a registered user access to the workspace");

      workspace.MapPut("/members/{userId}", (string userId, ChangeRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangeMemberRoleCommand(userId, body.Role), ct))
         .WithSummary("Change the role of a member");

      workspace.MapDelete("/members/{userId}", (string userId, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new RemoveMemberCommand(userId), ct))
         .WithSummary("Remove a member from the workspace");

      workspace.MapGet("/audit", (IDispatcher dispatcher, CancellationToken ct, int page = 1, int pageSize = 50) =>
            dispatcher.Send(new ListAuditQuery(page, pageSize), ct))
         .WithSummary("Who changed what, people and API tokens alike");
   }

   public static void MapApiTokens(this RouteGroupBuilder api)
   {
      var tokens = api.MapGroup("/tokens").WithTags("API tokens");

      tokens.MapGet("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new ListApiTokensQuery(), ct))
         .WithSummary("Personal access tokens of the current workspace");

      tokens.MapPost("", (CreateApiTokenRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new CreateApiTokenCommand(body.Name, body.CanWrite, body.ExpiresInDays), ct))
         .WithSummary("Issue a token for a script, integration or AI agent")
         .WithDescription("The secret is returned only by this call. Send it as `Authorization: Bearer fcf_…`.");

      tokens.MapDelete("/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new RevokeApiTokenCommand(id), ct))
         .WithSummary("Revoke a token");
   }
}
