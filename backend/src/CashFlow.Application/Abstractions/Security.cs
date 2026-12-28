using CashFlow.Domain;
using CashFlow.Domain.Identity;

namespace CashFlow.Application.Abstractions;

/// <summary>Who is acting and on which workspace. Resolved once per request, from a session token or an API token.</summary>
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

/// <summary>Holder behind <see cref="ICurrentUser"/>. The API fills it from the request; background work fills it explicitly.</summary>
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

   /// <summary>Scopes work that runs without a request (hosted services) to one workspace.</summary>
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

/// <summary>The MD5 scheme of the previous versions. Used to migrate users on first sign-in and, optionally, to keep a rollback possible.</summary>
public interface ILegacyPasswordHasher
{
   string Hash(string password);
}

public sealed record AccessToken(string Token, DateTime ExpiresAt);

public interface IAccessTokenIssuer
{
   AccessToken Issue(User user, string resourceId, WorkspaceRole role);
}

public sealed class AuthOptions
{
   public const string Section = "Auth";

   /// <summary>
   /// Key that signs session tokens and protects what is stored encrypted. At least 32 characters; never
   /// commit a real one. Changing it ends every session and makes what was encrypted with it unreadable.
   /// </summary>
   public string JwtSecret { get; set; } = string.Empty;
   /// <summary>
   /// Where the installation keeps a key it makes for itself when <see cref="JwtSecret"/> is not given.
   /// The file must outlive restarts: in a container it belongs in a volume.
   /// </summary>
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

   /// <summary>Salt configured in the legacy application (<c>AppSettings:Passwords:PasswordSalt</c>).</summary>
   public string LegacyPasswordSalt { get; set; } = string.Empty;

   /// <summary>Keeps the legacy MD5 column in sync so users can sign in after a rollback. Turn off once a rollback is no longer needed.</summary>
   public bool SyncLegacyPasswordHash { get; set; } = true;

   /// <summary>
   /// Time of day written into date columns. The legacy client saves local noon as UTC (15:00 for UTC-3);
   /// using the same value keeps the legacy ordering key consistent between both versions.
   /// </summary>
   public TimeSpan EntryTimeOfDay { get; set; } = new(15, 0, 0);
}
