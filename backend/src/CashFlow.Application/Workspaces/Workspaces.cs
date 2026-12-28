using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Identity;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

/// <summary>Creates another workspace (e.g. for a small business) and switches the session to it.</summary>
/// <param name="Currency">ISO 4217 code; when absent, the currency of the language the request is read in.</param>
[InteractiveOnly]
public sealed record CreateWorkspaceCommand(string Name, string? Currency = null) : ICommand<AuthResult>;

/// <summary>Switches the session to another workspace the user belongs to.</summary>
[InteractiveOnly]
public sealed record SwitchWorkspaceCommand(string WorkspaceId) : ICommand<AuthResult>;

/// <summary>Changes the name of the current workspace and, when given, the currency it is kept in.</summary>
[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record ChangeWorkspaceCommand(string Name, string? Currency = null) : ICommand<Unit>;

internal sealed class CreateWorkspaceHandler(CurrentUserAccount account, WorkspaceDirectory workspaces, Sessions sessions, AuditTrail audit)
   : IRequestHandler<CreateWorkspaceCommand, AuthResult>
{
   public async Task<AuthResult> Handle(CreateWorkspaceCommand request, CancellationToken ct)
   {
      var user = await account.GetAsync(ct);
      var member = await workspaces.CreateAsync(user, request.Name, ct, request.Currency);
      user.SelectWorkspace(member.ResourceID);
      audit.Record("workspace.create", member.ResourceID, request.Name);
      return await sessions.OpenAsync(user, null, ct);
   }
}

internal sealed class SwitchWorkspaceHandler(IAppDbContext db, CurrentUserAccount account, Sessions sessions)
   : IRequestHandler<SwitchWorkspaceCommand, AuthResult>
{
   public async Task<AuthResult> Handle(SwitchWorkspaceCommand request, CancellationToken ct)
   {
      var user = await account.GetAsync(ct);
      if (!await db.WorkspaceMembers.AnyAsync(x => x.UserID == user.UserID && x.ResourceID == request.WorkspaceId, ct))
         throw Errors.NotFound("Espaço");

      user.SelectWorkspace(request.WorkspaceId);
      return await sessions.OpenAsync(user, null, ct);
   }
}

internal sealed class ChangeWorkspaceHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<ChangeWorkspaceCommand, Unit>
{
   public async Task<Unit> Handle(ChangeWorkspaceCommand request, CancellationToken ct)
   {
      var workspace = await db.Workspaces.FirstOrDefaultAsync(x => x.ResourceID == user.ResourceId, ct) ?? throw Errors.NotFound("Espaço");
      var (name, currency) = (workspace.Name, workspace.Currency);
      workspace.Rename(request.Name);
      if (request.Currency is not null) workspace.ChangeCurrency(request.Currency);

      if (workspace.Name != name) audit.Record("workspace.rename", workspace.ResourceID, workspace.Name);
      // The amounts stay as they were recorded: the currency says how they are written, it converts nothing.
      if (workspace.Currency != currency) audit.Record("workspace.currency", workspace.ResourceID, $"{currency} → {workspace.Currency}");
      return Unit.Value;
   }
}
