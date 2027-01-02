using CashFlow.Application.Abstractions;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Auditing;
using CashFlow.Application.Workspaces;
using CashFlow.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CashFlow.Api.Endpoints;

/// <param name="Name">How the workspace is called.</param>
/// <param name="Currency">ISO 4217 code (BRL, USD). Optional: on creation it follows the language of the request, on change it stays as it is.</param>
public sealed record WorkspaceRequest(string Name, string? Currency = null);
public sealed record InviteRequest(string Email, WorkspaceRole Role);
public sealed record ChangeRoleRequest(WorkspaceRole Role);
public sealed record CreateApiTokenRequest(string Name, bool CanWrite = false, int? ExpiresInDays = null);
public sealed record UndoRequest(long[]? Ids = null, string? OperationId = null, bool DryRun = false);

public sealed class AuditParameters
{
   [FromQuery] public DateOnly? From { get; init; }
   [FromQuery] public DateOnly? To { get; init; }
   [FromQuery] public string? Actor { get; init; }
   [FromQuery] public long? TokenId { get; init; }
   [FromQuery] public string? OperationId { get; init; }
   [FromQuery] public string? Entity { get; init; }
   [FromQuery] public string? EntityId { get; init; }
   [FromQuery] public bool? Undoable { get; init; }
   [FromQuery] public int? Page { get; init; }
   [FromQuery] public int? PageSize { get; init; }

   public AuditFilter ToFilter() => new()
   {
      From = From, To = To, Actor = Actor, TokenId = TokenId, OperationId = OperationId, Entity = Entity, EntityId = EntityId, Undoable = Undoable
   };
}

internal static class WorkspaceEndpoints
{
   public static void MapWorkspaces(this RouteGroupBuilder api)
   {
      var workspace = api.MapGroup("/workspace").WithTags("Workspace");

      workspace.MapPost("", async (WorkspaceRequest body, IDispatcher dispatcher, SessionCookie cookie, CancellationToken ct) =>
            cookie.Open(await dispatcher.Send(new CreateWorkspaceCommand(body.Name, body.Currency), ct)))
         .WithSummary("Create another workspace and switch to it");

      workspace.MapPut("", (WorkspaceRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangeWorkspaceCommand(body.Name, body.Currency), ct))
         .WithSummary("Rename the current workspace or change its currency")
         .WithDescription("Changing the currency does not convert amounts.");

      workspace.MapGet("/members", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new ListMembersQuery(), ct))
         .WithSummary("People who share the current workspace");

      workspace.MapPut("/members/{userId}", (string userId, ChangeRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new ChangeMemberRoleCommand(userId, body.Role), ct))
         .WithSummary("Change the role of a member");

      workspace.MapDelete("/members/{userId}", (string userId, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new RemoveMemberCommand(userId), ct))
         .WithSummary("Remove a member from the workspace");

      workspace.MapGet("/invites", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new ListInvitesQuery(), ct))
         .WithSummary("Invitations not accepted yet");

      workspace.MapPost("/invites", (InviteRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new CreateInviteCommand(body.Email, body.Role), ct))
         .WithSummary("Invite a person to the workspace")
         .WithDescription("The link is `/invite#` followed by `token`. It works only for the invited e-mail, for 7 days.");

      workspace.MapDelete("/invites/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.NoContent(new RemoveInviteCommand(id), ct))
         .WithSummary("Remove an invitation. Its link stops working");

      workspace.MapGet("/audit", ([AsParameters] AuditParameters parameters, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ListAuditQuery(parameters.ToFilter(), parameters.Page ?? 1, parameters.PageSize ?? 50), ct))
         .WithSummary("Audit log of changes by people and API tokens")
         .WithDescription("Filter by period, author (`actor` = person | token | system, `tokenId`), operation (`operationId`), record type (`entity`) or record (`entityId`).");

      workspace.MapGet("/audit/operations", ([AsParameters] AuditParameters parameters, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ListOperationsQuery(parameters.ToFilter(), parameters.Page ?? 1, parameters.PageSize ?? 50), ct))
         .WithSummary("Operations of a period")
         .WithDescription("Calls with the same `X-Operation-Id` header form one operation. A call without it is its own operation.");

      workspace.MapGet("/audit/{id:long}", (long id, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new GetAuditRecordQuery(id), ct))
         .WithSummary("One audit record with the values before and after");

      workspace.MapPost("/audit/undo", (UndoRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new UndoAuditCommand(body.Ids, body.OperationId, body.DryRun), ct))
         .WithSummary("Undo audit records or a whole operation")
         .WithDescription("`dryRun` returns the result without writing. Records changed again afterwards are reported as conflicts and kept.");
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
