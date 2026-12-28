namespace CashFlow.Domain.Identity;

// The types in this file live in tables of their own: additive, invisible to the legacy application.

/// <summary>Strong password hash and lockout state of a user.</summary>
public class UserCredential
{
   private UserCredential() { }

   public string UserID { get; private set; } = default!;
   public string PasswordHash { get; private set; } = string.Empty;
   public int AccessFailedCount { get; private set; }
   public DateTime? LockoutEnd { get; private set; }
   public DateTime UpdatedAt { get; private set; }

   /// <summary>False for users of the previous version that have not signed in here yet.</summary>
   public bool HasPassword => PasswordHash.Length > 0;

   public static UserCredential For(string userId, string passwordHash, DateTime now) =>
      new() { UserID = userId, PasswordHash = passwordHash, UpdatedAt = now };

   public bool IsLockedOut(DateTime now) => LockoutEnd > now;

   public void SetPassword(string passwordHash, DateTime now)
   {
      PasswordHash = passwordHash;
      UpdatedAt = now;
   }

   /// <summary>Counts a wrong password; after too many in a row the user is locked out for a while.</summary>
   public void RegisterFailure(int maxAttempts, TimeSpan lockout, DateTime now)
   {
      AccessFailedCount++;
      if (AccessFailedCount < maxAttempts) return;
      LockoutEnd = now.Add(lockout);
      AccessFailedCount = 0;
   }

   public void RegisterSuccess()
   {
      AccessFailedCount = 0;
      LockoutEnd = null;
   }
}

/// <summary>Rotating refresh token of a browser session. Only the SHA-256 of the token is stored.</summary>
public class RefreshToken
{
   private RefreshToken() { }

   public long RefreshTokenID { get; private set; }
   public string UserID { get; private set; } = default!;
   public string TokenHash { get; private set; } = default!;

   /// <summary>Tokens issued from the same sign-in share a family; reusing a rotated token revokes the whole family.</summary>
   public string FamilyID { get; private set; } = default!;
   public DateTime CreatedAt { get; private set; }
   public DateTime ExpiresAt { get; private set; }
   public DateTime? RevokedAt { get; private set; }

   public bool WasRotated => RevokedAt.HasValue;

   public static RefreshToken Issue(string userId, string tokenHash, string? familyId, DateTime now, TimeSpan lifetime) => new()
   {
      UserID = userId,
      TokenHash = tokenHash,
      FamilyID = familyId ?? Guid.NewGuid().ToString("N"),
      CreatedAt = now,
      ExpiresAt = now.Add(lifetime)
   };

   public bool IsExpired(DateTime now) => ExpiresAt <= now;

   public void Revoke(DateTime now) => RevokedAt ??= now;
}

/// <summary>Personal access token for scripts, integrations and AI agents. Bound to one workspace.</summary>
public class ApiToken
{
   public const string ReadScope = "read";
   public const string WriteScope = "write";
   public const string SecretPrefix = "fcf_";

   private ApiToken() { }

   public long ApiTokenID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public string UserID { get; private set; } = default!;
   public string Name { get; private set; } = default!;

   /// <summary>First characters of the secret, shown in listings so the owner can recognise the token.</summary>
   public string Prefix { get; private set; } = default!;
   public string TokenHash { get; private set; } = default!;

   /// <summary>Space separated list: <c>read</c>, <c>write</c>.</summary>
   public string Scopes { get; private set; } = ReadScope;
   public DateTime CreatedAt { get; private set; }
   public DateTime? ExpiresAt { get; private set; }
   public DateTime? LastUsedAt { get; private set; }
   public DateTime? RevokedAt { get; private set; }

   public bool CanWrite => Scopes.Split(' ').Contains(WriteScope);

   /// <summary>Highest role the token may act with, whatever the role of who created it.</summary>
   public WorkspaceRole RoleCeiling => CanWrite ? WorkspaceRole.Editor : WorkspaceRole.Viewer;

   public static ApiToken Issue(string resourceId, string userId, string name, string secret, string tokenHash, bool canWrite, DateTime now, DateTime? expiresAt) => new()
   {
      ResourceID = resourceId,
      UserID = userId,
      Name = name,
      Prefix = secret[..Math.Min(secret.Length, 12)],
      TokenHash = tokenHash,
      Scopes = canWrite ? $"{ReadScope} {WriteScope}" : ReadScope,
      CreatedAt = now,
      ExpiresAt = expiresAt
   };

   public bool IsUsable(DateTime now) => RevokedAt is null && !(ExpiresAt <= now);

   public void Revoke(DateTime now) => RevokedAt ??= now;

   /// <summary>Records use at most once every few minutes, so reading with a token does not write on every request.</summary>
   public bool Touch(DateTime now)
   {
      if (LastUsedAt > now.AddMinutes(-5)) return false;
      LastUsedAt = now;
      return true;
   }
}
