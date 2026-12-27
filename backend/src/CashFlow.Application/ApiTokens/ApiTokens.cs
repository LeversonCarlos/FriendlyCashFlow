using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Identity;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.ApiTokens;

/// <param name="Prefix">First characters of the secret, to tell tokens apart.</param>
public sealed record ApiTokenDto(
   long Id, string Name, string Prefix, bool CanWrite, string OwnerName,
   DateTime CreatedAt, DateTime? ExpiresAt, DateTime? LastUsedAt, bool Active);

/// <param name="Secret">The token itself. Shown only now: it cannot be recovered later.</param>
public sealed record ApiTokenCreatedDto(ApiTokenDto Token, string Secret);

/// <summary>
/// Issues a personal access token for scripts, integrations and AI agents. The token works only on
/// the current workspace, reads or reads and writes, and never manages people, tokens or passwords.
/// </summary>
/// <param name="CanWrite">Allows creating and changing data, limited by the role of who creates the token.</param>
/// <param name="ExpiresInDays">Validity in days; without it the token is valid until revoked.</param>
[InteractiveOnly]
public sealed record CreateApiTokenCommand(string Name, bool CanWrite = false, int? ExpiresInDays = null) : ICommand<ApiTokenCreatedDto>;

/// <summary>Tokens of the current workspace: your own, or everyone's when you are an owner.</summary>
[InteractiveOnly]
public sealed record ListApiTokensQuery : IQuery<IReadOnlyList<ApiTokenDto>>;

[InteractiveOnly]
public sealed record RevokeApiTokenCommand(long Id) : ICommand<Unit>;

internal sealed class CreateApiTokenValidator : IValidator<CreateApiTokenCommand>
{
   public void Validate(CreateApiTokenCommand request, ValidationErrors errors)
   {
      if (string.IsNullOrWhiteSpace(request.Name)) errors.Add("name", "Preencha este campo.");
      else if (request.Name.Trim().Length > 100) errors.Add("name", "O texto deve ter no máximo {0} caracteres.", 100);
      if (request.ExpiresInDays is < 1 or > 3650) errors.Add("expiresInDays", "Informe uma validade entre 1 e 3650 dias.");
   }
}

internal sealed class CreateApiTokenHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, DateConvention dates)
   : IRequestHandler<CreateApiTokenCommand, ApiTokenCreatedDto>
{
   public async Task<ApiTokenCreatedDto> Handle(CreateApiTokenCommand request, CancellationToken ct)
   {
      if (request.CanWrite && user.Role < WorkspaceRole.Editor)
         throw Errors.Forbidden("Seu papel neste espaço permite apenas tokens de leitura.");

      var now = dates.UtcNow;
      var secret = ApiToken.SecretPrefix + Secrets.New();
      var token = ApiToken.Issue(
         user.ResourceId, user.UserId, request.Name.Trim(), secret, Secrets.Hash(secret), request.CanWrite, now,
         request.ExpiresInDays.HasValue ? now.AddDays(request.ExpiresInDays.Value) : null);
      db.ApiTokens.Add(token);
      await db.SaveChangesAsync(ct);

      audit.Record("token.create", token.ApiTokenID, $"{token.Name} · {token.Scopes}");
      return new ApiTokenCreatedDto(ApiTokenMapper.Map(token, user.UserName, now), secret);
   }
}

internal sealed class ListApiTokensHandler(IAppDbContext db, ICurrentUser user, DateConvention dates) : IRequestHandler<ListApiTokensQuery, IReadOnlyList<ApiTokenDto>>
{
   public async Task<IReadOnlyList<ApiTokenDto>> Handle(ListApiTokensQuery request, CancellationToken ct)
   {
      var everyone = user.Role == WorkspaceRole.Owner;
      var rows = await db.ApiTokens.AsNoTracking()
         .Where(x => x.ResourceID == user.ResourceId && x.RevokedAt == null && (everyone || x.UserID == user.UserId))
         .Join(db.Users, t => t.UserID, u => u.UserID, (t, u) => new { Token = t, Owner = u.Text })
         .OrderByDescending(x => x.Token.ApiTokenID)
         .ToListAsync(ct);
      var now = dates.UtcNow;
      return [.. rows.Select(x => ApiTokenMapper.Map(x.Token, x.Owner, now))];
   }
}

internal sealed class RevokeApiTokenHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit, DateConvention dates) : IRequestHandler<RevokeApiTokenCommand, Unit>
{
   public async Task<Unit> Handle(RevokeApiTokenCommand request, CancellationToken ct)
   {
      var token = await db.ApiTokens.FirstOrDefaultAsync(x => x.ApiTokenID == request.Id && x.ResourceID == user.ResourceId, ct)
         ?? throw Errors.NotFound("Token");
      if (token.UserID != user.UserId && user.Role != WorkspaceRole.Owner) throw Errors.Forbidden();

      token.Revoke(dates.UtcNow);
      audit.Record("token.revoke", token.ApiTokenID, token.Name);
      return Unit.Value;
   }
}

internal static class ApiTokenMapper
{
   public static ApiTokenDto Map(ApiToken token, string ownerName, DateTime now) => new(
      token.ApiTokenID, token.Name, token.Prefix, token.CanWrite, ownerName,
      DateTime.SpecifyKind(token.CreatedAt, DateTimeKind.Utc), Utc(token.ExpiresAt), Utc(token.LastUsedAt), token.IsUsable(now));

   private static DateTime? Utc(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : null;
}

/// <summary>Who an API token acts as.</summary>
public sealed record ApiTokenIdentity(long TokenId, string TokenName, string UserId, string UserName, string ResourceId, WorkspaceRole Role);

/// <summary>Resolves the secret presented by a client into the identity it acts as. Used by the API on every token request.</summary>
public sealed class ApiTokenAuthenticator(IAppDbContext db, DateConvention dates)
{
   public async Task<ApiTokenIdentity?> AuthenticateAsync(string secret, CancellationToken ct = default)
   {
      if (string.IsNullOrEmpty(secret) || !secret.StartsWith(ApiToken.SecretPrefix, StringComparison.Ordinal) || secret.Length > 200) return null;

      var now = dates.UtcNow;
      var hash = Secrets.Hash(secret);
      var token = await db.ApiTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
      if (token is null || !token.IsUsable(now)) return null;

      // The token never outranks its creator: if they were demoted or left the workspace, so was the token.
      var owner = await db.WorkspaceMembers.AsNoTracking()
         .Where(x => x.ResourceID == token.ResourceID && x.UserID == token.UserID)
         .Join(db.Users, m => m.UserID, u => u.UserID, (m, u) => new { m.Role, u.Text, u.RowStatus })
         .FirstOrDefaultAsync(ct);
      if (owner is null || owner.RowStatus != (short)RowStatus.Active) return null;

      if (token.Touch(now)) await db.SaveChangesAsync(ct);
      var role = (WorkspaceRole)Math.Min(owner.Role, (short)token.RoleCeiling);
      return new ApiTokenIdentity(token.ApiTokenID, token.Name, token.UserID, owner.Text, token.ResourceID, role);
   }
}
