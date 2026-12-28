using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using CashFlow.Domain.Common;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Identity;

/// <summary>Signs a user in with e-mail and password.</summary>
/// <remarks>Runs outside the unit of work because a failed attempt must still be counted.</remarks>
[Anonymous, WithoutTransaction]
public sealed record LoginCommand(string Email, string Password) : ICommand<AuthResult>;

internal sealed class LoginHandler(
   IAppDbContext db, Sessions sessions, PasswordKeeper passwords, IPasswordHasher hasher, ILegacyPasswordHasher legacyHasher,
   IOptions<AuthOptions> options, DateConvention dates)
   : IRequestHandler<LoginCommand, AuthResult>
{
   public async Task<AuthResult> Handle(LoginCommand request, CancellationToken ct)
   {
      var user = await FindUserAsync(request.Email, ct);
      if (user is null)
      {
         // Same work and same answer as a wrong password, so the response does not reveal which e-mails exist.
         hasher.Hash(request.Password ?? string.Empty);
         throw InvalidCredentials();
      }

      var now = dates.UtcNow;
      var credential = await db.UserCredentials.FirstOrDefaultAsync(x => x.UserID == user.UserID, ct);
      if (credential is null)
      {
         credential = UserCredential.For(user.UserID, string.Empty, now);
         db.UserCredentials.Add(credential);
      }
      if (credential.IsLockedOut(now))
         throw Errors.Locked("Muitas tentativas inválidas. Aguarde alguns minutos e tente novamente.");

      if (!Matches(user, credential, request.Password ?? string.Empty))
      {
         credential.RegisterFailure(options.Value.MaxFailedAttempts, TimeSpan.FromMinutes(options.Value.LockoutMinutes), now);
         await db.SaveChangesAsync(ct);
         throw InvalidCredentials();
      }

      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      credential.RegisterSuccess();
      var result = await sessions.OpenAsync(user, null, ct);
      await db.SaveChangesAsync(ct);
      await transaction.CommitAsync(ct);
      return result;
   }

   private async Task<User?> FindUserAsync(string? email, CancellationToken ct)
   {
      try
      {
         var userName = Email.Normalize(email);
         return await db.Users.FirstOrDefaultAsync(x => x.UserName == userName && x.RowStatus == (short)RowStatus.Active, ct);
      }
      catch (DomainException)
      {
         return null;
      }
   }

   /// <summary>
   /// Checks the password. A user of the previous version has only the legacy hash: when it matches,
   /// the password is re-hashed with the current algorithm and the legacy hash is never consulted again.
   /// </summary>
   private bool Matches(User user, UserCredential credential, string password)
   {
      if (credential.HasPassword) return hasher.Verify(credential.PasswordHash, password);
      if (!FixedTimeEquals(legacyHasher.Hash(password), user.PasswordHash)) return false;

      passwords.Change(user, credential, password);
      return true;
   }

   private static bool FixedTimeEquals(string a, string b) =>
      System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));

   private static AppException InvalidCredentials() => Errors.Unauthorized("E-mail ou senha inválidos.");
}
