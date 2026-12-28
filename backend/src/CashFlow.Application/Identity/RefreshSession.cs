using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Identity;

/// <summary>Exchanges a refresh token for a new session. Each refresh token works once.</summary>
/// <remarks>Runs outside the unit of work because revoking a stolen session must survive the failure it reports.</remarks>
[Anonymous, WithoutTransaction]
public sealed record RefreshSessionCommand(string RefreshToken) : ICommand<AuthResult>;

/// <summary>Ends the session the refresh token belongs to.</summary>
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
         // A token that was already exchanged is being presented again: someone else may hold a copy.
         // The whole family is revoked, which signs out both the owner and the thief.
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
