using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Identity;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

public sealed record InviteDto(long Id, string Email, WorkspaceRole Role, string? Token, DateTime CreatedAt, DateTime ExpiresAt, bool Expired);

public sealed record InvitationDto(string Workspace, string InvitedBy, WorkspaceRole Role, string Email, bool HasAccount);

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record ListInvitesQuery : IQuery<IReadOnlyList<InviteDto>>;

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record CreateInviteCommand(string Email, WorkspaceRole Role) : ICommand<InviteDto>;

[InteractiveOnly, RequireRole(WorkspaceRole.Owner)]
public sealed record RemoveInviteCommand(long Id) : ICommand<Unit>;

[Anonymous]
public sealed record ReadInvitationQuery(string Token) : IQuery<InvitationDto>;

[InteractiveOnly]
public sealed record AcceptInvitationCommand(string Token) : ICommand<AuthResult>;

internal sealed class ListInvitesHandler(IAppDbContext db, ICurrentUser user, ISecretProtector protector, DateConvention dates)
   : IRequestHandler<ListInvitesQuery, IReadOnlyList<InviteDto>>
{
   public async Task<IReadOnlyList<InviteDto>> Handle(ListInvitesQuery request, CancellationToken ct)
   {
      var invites = await db.WorkspaceInvites.AsNoTracking()
         .Where(x => x.ResourceID == user.ResourceId)
         .OrderByDescending(x => x.WorkspaceInviteID)
         .ToListAsync(ct);
      var now = dates.UtcNow;
      return [.. invites.Select(x => InviteMapper.Map(x, x.IsExpired(now) ? null : protector.Unprotect(x.TokenCipher), now))];
   }
}

internal sealed class CreateInviteHandler(IAppDbContext db, ICurrentUser user, ISecretProtector protector, AuditTrail audit, DateConvention dates)
   : IRequestHandler<CreateInviteCommand, InviteDto>
{
   public async Task<InviteDto> Handle(CreateInviteCommand request, CancellationToken ct)
   {
      var now = dates.UtcNow;
      var token = Secrets.New();
      var invite = WorkspaceInvite.Issue(
         user.ResourceId, request.Email, request.Role, Secrets.Hash(token), protector.Protect(token), user.UserId, now);
      if (await db.WorkspaceMembers.AnyAsync(x => x.ResourceID == invite.ResourceID && db.Users.Any(u => u.UserID == x.UserID && u.UserName == invite.Email), ct))
         throw Errors.Conflict("Esta pessoa já participa do espaço.");

      var earlier = await db.WorkspaceInvites.Where(x => x.ResourceID == invite.ResourceID && x.Email == invite.Email).ToListAsync(ct);
      if (earlier.Exists(x => !x.IsExpired(now))) throw Errors.Conflict("Já existe um convite para este e-mail.");

      db.WorkspaceInvites.RemoveRange(earlier);
      db.WorkspaceInvites.Add(invite);
      await db.SaveChangesAsync(ct);

      audit.Record("invite.create", invite.WorkspaceInviteID, $"{invite.Email} · {invite.Level}");
      return InviteMapper.Map(invite, token, now);
   }
}

internal sealed class RemoveInviteHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<RemoveInviteCommand, Unit>
{
   public async Task<Unit> Handle(RemoveInviteCommand request, CancellationToken ct)
   {
      var invite = await db.WorkspaceInvites.FirstOrDefaultAsync(x => x.WorkspaceInviteID == request.Id && x.ResourceID == user.ResourceId, ct)
         ?? throw Errors.NotFound("Convite");
      db.WorkspaceInvites.Remove(invite);
      audit.Record("invite.remove", invite.WorkspaceInviteID, invite.Email);
      return Unit.Value;
   }
}

internal sealed class ReadInvitationHandler(IAppDbContext db, Invitations invitations) : IRequestHandler<ReadInvitationQuery, InvitationDto>
{
   public async Task<InvitationDto> Handle(ReadInvitationQuery request, CancellationToken ct)
   {
      var invite = await invitations.FindAsync(request.Token, ct);
      var workspace = await db.Workspaces.AsNoTracking().Where(x => x.ResourceID == invite.ResourceID).Select(x => x.Name).FirstAsync(ct);
      var host = await db.Users.AsNoTracking().Where(x => x.UserID == invite.CreatedBy).Select(x => x.Text).FirstAsync(ct);
      var hasAccount = await db.Users.AnyAsync(x => x.UserName == invite.Email, ct);
      return new InvitationDto(workspace, host, invite.Level, invite.Email, hasAccount);
   }
}

internal sealed class AcceptInvitationHandler(CurrentUserAccount account, Invitations invitations) : IRequestHandler<AcceptInvitationCommand, AuthResult>
{
   public async Task<AuthResult> Handle(AcceptInvitationCommand request, CancellationToken ct) =>
      await invitations.AcceptAsync(await account.GetAsync(ct), request.Token, ct);
}

internal static class InviteMapper
{
   public static InviteDto Map(WorkspaceInvite invite, string? token, DateTime now) => new(
      invite.WorkspaceInviteID, invite.Email, invite.Level, token,
      DateTime.SpecifyKind(invite.CreatedAt, DateTimeKind.Utc), DateTime.SpecifyKind(invite.ExpiresAt, DateTimeKind.Utc), invite.IsExpired(now));
}

public sealed class Invitations(IAppDbContext db, Sessions sessions, AuditTrail audit, DateConvention dates)
{
   public async Task<WorkspaceInvite> FindAsync(string? token, CancellationToken ct)
   {
      var hash = Secrets.Hash(token ?? string.Empty);
      var invite = await db.WorkspaceInvites.AsNoTracking().FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
      return invite is null || invite.IsExpired(dates.UtcNow) ? throw NoLongerValid() : invite;
   }

   public async Task<WorkspaceInvite> FindForAsync(string email, string? token, CancellationToken ct)
   {
      var invite = await FindAsync(token, ct);
      return invite.IsFor(email) ? invite : throw Errors.Forbidden("Este convite é para outro e-mail.");
   }

   public async Task<AuthResult> AcceptAsync(User user, string token, CancellationToken ct)
   {
      var invite = await FindForAsync(user.UserName, token, ct);
      if (await db.WorkspaceMembers.AnyAsync(x => x.ResourceID == invite.ResourceID && x.UserID == user.UserID, ct))
         throw Errors.Conflict("Você já participa deste espaço.");

      // When two people open the same link at once, only one deletes the row.
      if (await db.WorkspaceInvites.Where(x => x.WorkspaceInviteID == invite.WorkspaceInviteID).ExecuteDeleteAsync(ct) == 0) throw NoLongerValid();

      db.WorkspaceMembers.Add(WorkspaceMember.Join(invite.ResourceID, user.UserID, invite.Level));
      user.SelectWorkspace(invite.ResourceID);
      await db.SaveChangesAsync(ct);

      var session = await sessions.OpenAsync(user, null, ct);
      audit.Record("member.join", user.UserID, $"{user.UserName} · {invite.Level}");
      return session;
   }

   private static AppException NoLongerValid() => Errors.Gone("Este convite não vale mais. Peça um novo a quem convidou você.");
}
