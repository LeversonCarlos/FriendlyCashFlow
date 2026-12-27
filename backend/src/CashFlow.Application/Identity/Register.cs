using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Identity;

/// <summary>Creates a user with a workspace of their own, ready to use, and signs them in.</summary>
[Anonymous]
public sealed record RegisterCommand(string Name, string Email, string Password) : ICommand<AuthResult>;

internal sealed class RegisterValidator(PasswordPolicy policy) : IValidator<RegisterCommand>
{
   public void Validate(RegisterCommand request, ValidationErrors errors)
   {
      if (string.IsNullOrWhiteSpace(request.Name)) errors.Add("name", "Preencha este campo.");
      if (string.IsNullOrWhiteSpace(request.Email)) errors.Add("email", "Preencha este campo.");
      policy.Check(request.Password, "password", errors);
   }
}

internal sealed class RegisterHandler(
   IAppDbContext db, Sessions sessions, PasswordKeeper passwords, IOptions<AuthOptions> options)
   : IRequestHandler<RegisterCommand, AuthResult>
{
   public async Task<AuthResult> Handle(RegisterCommand request, CancellationToken ct)
   {
      if (!options.Value.AllowRegistration) throw Errors.Forbidden("O cadastro de novos usuários está desativado neste servidor.");

      var email = Email.Normalize(request.Email);
      if (await db.Users.AnyAsync(x => x.UserName == email, ct)) throw Errors.Conflict("Já existe uma conta com este e-mail.");

      var user = User.Register(email, request.Name, passwords.LegacyHashOf(request.Password));
      db.Users.Add(user);
      db.UserCredentials.Add(passwords.NewCredential(user.UserID, request.Password));
      await db.SaveChangesAsync(ct);
      return await sessions.OpenAsync(user, null, ct);
   }
}

/// <summary>What a password must look like. Length beats composition rules, so that is all we ask.</summary>
public sealed class PasswordPolicy(IOptions<AuthOptions> options)
{
   public const int MaxLength = 128;

   public void Check(string? password, string field, ValidationErrors errors)
   {
      var minimum = options.Value.PasswordMinimumLength;
      if (string.IsNullOrEmpty(password) || password.Length < minimum) errors.Add(field, "A senha deve ter ao menos {0} caracteres.", minimum);
      else if (password.Length > MaxLength) errors.Add(field, "A senha deve ter no máximo {0} caracteres.", MaxLength);
   }
}

/// <summary>Stores passwords: a strong hash for v8 and, while a rollback must stay possible, the hash the previous version expects.</summary>
public sealed class PasswordKeeper(
   IPasswordHasher hasher, ILegacyPasswordHasher legacyHasher, IOptions<CompatibilityOptions> compatibility, DateConvention dates)
{
   /// <summary>Written to the legacy column when it is no longer kept in sync; never matches a legacy hash.</summary>
   private const string ManagedByV8 = "v8";

   public string LegacyHashOf(string password) =>
      compatibility.Value.SyncLegacyPasswordHash ? legacyHasher.Hash(password) : ManagedByV8;

   public UserCredential NewCredential(string userId, string password) => UserCredential.For(userId, hasher.Hash(password), dates.UtcNow);

   public void Change(User user, UserCredential credential, string password)
   {
      credential.SetPassword(hasher.Hash(password), dates.UtcNow);
      user.ReplaceLegacyPasswordHash(LegacyHashOf(password));
   }
}
