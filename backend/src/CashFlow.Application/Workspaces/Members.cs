using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Common;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

public sealed record MemberDto(string UserId, string Name, string Email, WorkspaceRole Role, bool You);

/// <summary>People who share the current workspace.</summary>
/// <remarks>Names and e-mail addresses are not ledger data: a program holding a token has no use for them.</remarks>
[InteractiveOnly]
public sealed record ListMembersQuery : IQuery<IReadOnlyList<MemberDto>>;

/// <summary>Gives a registered user access to the current workspace.</summary>
/// <param name="Role"><c>Viewer</c> only reads, <c>Editor</c> records and changes entries, <c>Owner</c> also manages people and imports.</param>
[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record AddMemberCommand(string Email, WorkspaceRole Role) : ICommand<MemberDto>;

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record ChangeMemberRoleCommand(string UserId, WorkspaceRole Role) : ICommand<Unit>;

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record RemoveMemberCommand(string UserId) : ICommand<Unit>;

internal sealed class ListMembersHandler(IAppDbContext db, ICurrentUser user) : IRequestHandler<ListMembersQuery, IReadOnlyList<MemberDto>>
{
   public async Task<IReadOnlyList<MemberDto>> Handle(ListMembersQuery request, CancellationToken ct)
   {
      var members = await db.WorkspaceMembers.AsNoTracking()
         .Where(x => x.ResourceID == user.ResourceId)
         .Join(db.Users, m => m.UserID, u => u.UserID, (m, u) => new { u.UserID, u.Text, u.UserName, m.Role })
         .OrderByDescending(x => x.Role).ThenBy(x => x.Text)
         .ToListAsync(ct);
      return [.. members.Select(x => new MemberDto(x.UserID, x.Text, x.UserName, (WorkspaceRole)x.Role, x.UserID == user.UserId))];
   }
}

internal sealed class AddMemberHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<AddMemberCommand, MemberDto>
{
   public async Task<MemberDto> Handle(AddMemberCommand request, CancellationToken ct)
   {
      var email = Email.Normalize(request.Email);
      var invited = await db.Users.FirstOrDefaultAsync(x => x.UserName == email && x.RowStatus == (short)RowStatus.Active, ct)
         ?? throw Errors.Validation("email", "Não há conta com este e-mail. Peça para a pessoa se cadastrar primeiro.");
      if (await db.WorkspaceMembers.AnyAsync(x => x.ResourceID == user.ResourceId && x.UserID == invited.UserID, ct))
         throw Errors.Conflict("Esta pessoa já participa do espaço.");

      var member = WorkspaceMember.Join(user.ResourceId, invited.UserID, request.Role);
      db.WorkspaceMembers.Add(member);
      db.UserResources.Add(UserResource.Link(invited.UserID, user.ResourceId));
      audit.Record("member.add", invited.UserID, $"{invited.UserName} · {member.Level}");
      return new MemberDto(invited.UserID, invited.Text, invited.UserName, member.Level, false);
   }
}

internal sealed class ChangeMemberRoleHandler(IAppDbContext db, MemberRules rules, AuditTrail audit)
   : IRequestHandler<ChangeMemberRoleCommand, Unit>
{
   public async Task<Unit> Handle(ChangeMemberRoleCommand request, CancellationToken ct)
   {
      var member = await rules.FindAsync(request.UserId, ct);
      if (member.IsOwner && request.Role != WorkspaceRole.Owner) await rules.EnsureAnotherOwnerAsync(member, ct);

      member.ChangeRole(request.Role);
      await db.SaveChangesAsync(ct);
      await rules.MirrorRoleAsync(member, ct);
      audit.Record("member.role", member.UserID, member.Level.ToString());
      return Unit.Value;
   }
}

internal sealed class RemoveMemberHandler(IAppDbContext db, MemberRules rules, AuditTrail audit) : IRequestHandler<RemoveMemberCommand, Unit>
{
   public async Task<Unit> Handle(RemoveMemberCommand request, CancellationToken ct)
   {
      var member = await rules.FindAsync(request.UserId, ct);
      if (member.IsOwner) await rules.EnsureAnotherOwnerAsync(member, ct);

      db.WorkspaceMembers.Remove(member);
      db.UserResources.RemoveRange(await db.UserResources.Where(x => x.UserID == member.UserID && x.ResourceID == member.ResourceID).ToListAsync(ct));
      db.UserRoles.RemoveRange(await db.UserRoles.Where(x => x.UserID == member.UserID && x.ResourceID == member.ResourceID).ToListAsync(ct));
      db.ApiTokens.RemoveRange(await db.ApiTokens.Where(x => x.UserID == member.UserID && x.ResourceID == member.ResourceID).ToListAsync(ct));
      audit.Record("member.remove", member.UserID);
      return Unit.Value;
   }
}

public sealed class MemberRules(IAppDbContext db, ICurrentUser user)
{
   public async Task<WorkspaceMember> FindAsync(string userId, CancellationToken ct) =>
      await db.WorkspaceMembers.FirstOrDefaultAsync(x => x.ResourceID == user.ResourceId && x.UserID == userId, ct) ?? throw Errors.NotFound("Participante");

   /// <summary>A workspace never stays without an owner, or nobody could manage it again.</summary>
   public async Task EnsureAnotherOwnerAsync(WorkspaceMember leaving, CancellationToken ct)
   {
      var owner = (short)WorkspaceRole.Owner;
      if (!await db.WorkspaceMembers.AnyAsync(x => x.ResourceID == leaving.ResourceID && x.UserID != leaving.UserID && x.Role == owner, ct))
         throw Errors.Conflict("O espaço precisa de ao menos um proprietário.");
   }

   /// <summary>Keeps the legacy role rows in step when the member has this workspace selected.</summary>
   public async Task MirrorRoleAsync(WorkspaceMember member, CancellationToken ct)
   {
      var current = await db.UserRoles.Where(x => x.UserID == member.UserID && x.ResourceID == member.ResourceID).ToListAsync(ct);
      if (current.Count == 0) return;

      var granted = UserRole.Grant(member.UserID, member.ResourceID, member.Level).ToList();
      db.UserRoles.RemoveRange(current.Where(x => granted.All(g => g.RoleID != x.RoleID)));
      db.UserRoles.AddRange(granted.Where(g => current.All(x => x.RoleID != g.RoleID)));
   }
}
