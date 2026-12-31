using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Identity;

/// <summary>Outside the unit of work: revoking a stolen session must survive the failure it reports.</summary>
[Anonymous, WithoutTransaction]
public sealed record RefreshSessionCommand(string RefreshToken) : ICommand<AuthResult>;

[Anonymous]
public sealed record LogoutCommand(string RefreshToken) : ICommand<Unit>;

internal sealed class RefreshSessionHandler(IAppDbContext db, Sessions sessions, DateConvention dates) : IRequestHandler<RefreshSessionCommand, AuthResult>
{
   public async Task<AuthResult> Handle(RefreshSessionCommand request, CancellationToken ct)
   {
      var now = dates.UtcNow;
      var hash = Secrets.Hash(request.RefreshToken ?? string.Empty);
      var token = await db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct) ?? throw Expired();

      if (token.WasRotated)
      {
         // A token used twice may have been stolen: the whole family is revoked.
         foreach (var sibling in await db.RefreshTokens.Where(x => x.FamilyID == token.FamilyID && x.RevokedAt == null).ToListAsync(ct))
            sibling.Revoke(now);
         await db.SaveChangesAsync(ct);
         throw Expired();
      }
      if (token.IsExpired(now)) throw Expired();

      var user = await db.Users.FirstOrDefaultAsync(x => x.UserID == token.UserID && x.RowStatus == (short)RowStatus.Active, ct) ?? throw Expired();

      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      token.Revoke(now);
      var result = await sessions.OpenAsync(user, token.FamilyID, ct);
      await db.SaveChangesAsync(ct);
      await transaction.CommitAsync(ct);
      return result;
   }

   private static AppException Expired() => Errors.Unauthorized("Sessão expirada. Entre novamente.");
}

internal sealed class LogoutHandler(IAppDbContext db, DateConvention dates) : IRequestHandler<LogoutCommand, Unit>
{
   public async Task<Unit> Handle(LogoutCommand request, CancellationToken ct)
   {
      var hash = Secrets.Hash(request.RefreshToken ?? string.Empty);
      var token = await db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
      if (token is null) return Unit.Value;

      var now = dates.UtcNow;
      foreach (var sibling in await db.RefreshTokens.Where(x => x.FamilyID == token.FamilyID && x.RevokedAt == null).ToListAsync(ct))
         sibling.Revoke(now);
      return Unit.Value;
   }
}
