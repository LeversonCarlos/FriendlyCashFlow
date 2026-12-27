using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Identity;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

/// <summary>Creates another workspace (e.g. for a small business) and switches the session to it.</summary>
[InteractiveOnly]
public sealed record CreateWorkspaceCommand(string Name) : ICommand<AuthResult>;

/// <summary>Switches the session to another workspace the user belongs to.</summary>
[InteractiveOnly]
public sealed record SwitchWorkspaceCommand(string WorkspaceId) : ICommand<AuthResult>;

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record RenameWorkspaceCommand(string Name) : ICommand<Unit>;

internal sealed class CreateWorkspaceHandler(CurrentUserAccount account, WorkspaceDirectory workspaces, Sessions sessions, AuditTrail audit)
   : IRequestHandler<CreateWorkspaceCommand, AuthResult>
{
   public async Task<AuthResult> Handle(CreateWorkspaceCommand request, CancellationToken ct)
   {
      var user = await account.GetAsync(ct);
      var member = await workspaces.CreateAsync(user, request.Name, ct);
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

internal sealed class RenameWorkspaceHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<RenameWorkspaceCommand, Unit>
{
   public async Task<Unit> Handle(RenameWorkspaceCommand request, CancellationToken ct)
   {
      var workspace = await db.Workspaces.FirstOrDefaultAsync(x => x.ResourceID == user.ResourceId, ct) ?? throw Errors.NotFound("Espaço");
      workspace.Rename(request.Name);
      audit.Record("workspace.rename", workspace.ResourceID, workspace.Name);
      return Unit.Value;
   }
}
