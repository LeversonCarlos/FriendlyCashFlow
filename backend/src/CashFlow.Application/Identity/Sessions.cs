using System.Security.Cryptography;
using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Identity;

/// <summary>Secrets handed to clients (refresh tokens, API tokens): random, shown once, stored only as a hash.</summary>
public static class Secrets
{
   public static string New(int bytes = 32) =>
      Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

   /// <summary>SHA-256 is enough here: the secrets are long and random, so there is nothing to brute-force.</summary>
   public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}

/// <summary>Opens and renews sessions, and tells who the signed-in user is.</summary>
public sealed class Sessions(
   IAppDbContext db, CurrentUser session, WorkspaceDirectory workspaces, IAccessTokenIssuer accessTokens,
   IOptions<AuthOptions> options, DateConvention dates)
{
   /// <summary>Signs the user in on a workspace for the rest of the request and issues the tokens of the session.</summary>
   /// <param name="familyId">Family of the refresh token being rotated; a new family on sign-in.</param>
   public async Task<AuthResult> OpenAsync(User user, string? familyId, CancellationToken ct)
   {
      var member = await workspaces.EnterAsync(user, ct);
      session.SignIn(user.UserID, user.Text, member.ResourceID, member.Level);

      var secret = Secrets.New();
      db.RefreshTokens.Add(RefreshToken.Issue(user.UserID, Secrets.Hash(secret), familyId, dates.UtcNow, TimeSpan.FromDays(options.Value.RefreshTokenDays)));
      var access = accessTokens.Issue(user, member.ResourceID, member.Level);
      return new AuthResult(access.Token, access.ExpiresAt, secret, await DescribeAsync(user, ct));
   }

   public async Task<MeDto> DescribeAsync(User user, CancellationToken ct)
   {
      var memberships = await db.WorkspaceMembers.AsNoTracking()
         .Where(x => x.UserID == user.UserID)
         .Join(db.Workspaces, m => m.ResourceID, w => w.ResourceID, (m, w) => new { w.ResourceID, w.Name, w.Currency, m.Role })
         .OrderBy(x => x.Name)
         .ToListAsync(ct);
      var all = memberships
         .Select(x => new WorkspaceDto(x.ResourceID, x.Name, (WorkspaceRole)x.Role, x.ResourceID == session.ResourceId, x.Currency))
         .ToList();
      var current = all.FirstOrDefault(x => x.Current) ?? throw Errors.Forbidden("Você não participa mais deste espaço.");

      return new MeDto(
         user.UserID, user.Text, user.UserName,
         session.ActorType == ActorType.ApiToken ? "apiToken" : "user",
         session.Role >= WorkspaceRole.Editor,
         current with { Role = session.Role }, all);
   }

   public async Task RevokeAllAsync(string userId, CancellationToken ct)
   {
      var now = dates.UtcNow;
      foreach (var token in await db.RefreshTokens.Where(x => x.UserID == userId && x.RevokedAt == null).ToListAsync(ct)) token.Revoke(now);
   }
}
