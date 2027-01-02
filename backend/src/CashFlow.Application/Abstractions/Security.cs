using CashFlow.Domain;
using CashFlow.Domain.Identity;

namespace CashFlow.Application.Abstractions;

public interface ICurrentUser
{
   bool IsAuthenticated { get; }
   string UserId { get; }
   string UserName { get; }
   string ResourceId { get; }
   WorkspaceRole Role { get; }
   ActorType ActorType { get; }
   string ActorId { get; }
   string ActorName { get; }
}

public sealed class CurrentUser : ICurrentUser
{
   public bool IsAuthenticated { get; private set; }
   public string UserId { get; private set; } = string.Empty;
   public string UserName { get; private set; } = string.Empty;
   public string ResourceId { get; private set; } = string.Empty;
   public WorkspaceRole Role { get; private set; }
   public ActorType ActorType { get; private set; }
   public string ActorId { get; private set; } = string.Empty;
   public string ActorName { get; private set; } = string.Empty;

   public void SignIn(string userId, string userName, string resourceId, WorkspaceRole role)
   {
      IsAuthenticated = true;
      UserId = ActorId = userId;
      UserName = ActorName = userName;
      ResourceId = resourceId;
      Role = role;
      ActorType = ActorType.User;
   }

   public void SignInWithToken(string userId, string userName, string resourceId, WorkspaceRole role, long tokenId, string tokenName)
   {
      SignIn(userId, userName, resourceId, role);
      ActorType = ActorType.ApiToken;
      ActorId = tokenId.ToString();
      ActorName = tokenName;
   }

   public void ActAsSystem(string resourceId)
   {
      SignIn("system", "system", resourceId, WorkspaceRole.Owner);
      ActorType = ActorType.System;
   }
}

public interface IPasswordHasher
{
   string Hash(string password);
   bool Verify(string hash, string password);
}

public interface ILegacyPasswordHasher
{
   string Hash(string password);
}

public interface ISecretProtector
{
   string Protect(string secret);

   string? Unprotect(string cipher);
}

public sealed record AccessToken(string Token, DateTime ExpiresAt);

public interface IAccessTokenIssuer
{
   AccessToken Issue(User user, string resourceId, WorkspaceRole role);
}

public sealed class AuthOptions
{
   public const string Section = "Auth";

   /// <summary>At least 32 characters. Changing it ends every session and makes the encrypted values unreadable.</summary>
   public string JwtSecret { get; set; } = string.Empty;
   public string JwtSecretFile { get; set; } = string.Empty;
   public string Issuer { get; set; } = "friendly-cash-flow";
   public string Audience { get; set; } = "friendly-cash-flow";
   public int AccessTokenMinutes { get; set; } = 15;
   public int RefreshTokenDays { get; set; } = 30;
   public int PasswordMinimumLength { get; set; } = 8;
   public int MaxFailedAttempts { get; set; } = 5;
   public int LockoutMinutes { get; set; } = 15;
   public bool AllowRegistration { get; set; } = true;
}

public sealed class CompatibilityOptions
{
   public const string Section = "Compatibility";

   /// <summary>AppSettings:Passwords:PasswordSalt of version 6.</summary>
   public string LegacyPasswordSalt { get; set; } = string.Empty;

   /// <summary>Keeps the version 6 hash in sync, so users can sign in after a rollback.</summary>
   public bool SyncLegacyPasswordHash { get; set; } = true;

   /// <summary>Version 6 saves local noon as UTC (15:00 for UTC-3). The same value keeps its ordering key consistent.</summary>
   public TimeSpan EntryTimeOfDay { get; set; } = new(15, 0, 0);
}
