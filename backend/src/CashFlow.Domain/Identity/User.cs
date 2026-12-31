using CashFlow.Domain.Common;

namespace CashFlow.Domain.Identity;

public class User : LegacyEntity
{
   public const int NameMaxLength = 100;

   private User() { }

   public string UserID { get; private set; } = default!;

   public string UserName { get; private set; } = default!;

   /// <summary>MD5 of version 6, kept for a rollback. The sign-in uses UserCredential.</summary>
   public string PasswordHash { get; private set; } = default!;

   public string Text { get; private set; } = default!;
   public string? SelectedResourceID { get; private set; }
   public DateTime JoinDate { get; private set; }

   public bool AwaitsActivation => RowStatus == (short)Domain.RowStatus.Temporary;

   public static User Register(string email, string name, string legacyPasswordHash) => new()
   {
      UserID = Guid.NewGuid().ToString(),
      UserName = Email.Normalize(email),
      Text = Require.Text(name, "name", NameMaxLength),
      PasswordHash = legacyPasswordHash,
      JoinDate = DateTime.Now
   };

   public void Rename(string name) => Text = Require.Text(name, "name", NameMaxLength);

   public void SelectWorkspace(string resourceId) => SelectedResourceID = resourceId;

   public void ReplaceLegacyPasswordHash(string hash) => PasswordHash = hash;
}

public static class Email
{
   public static string Normalize(string? value)
   {
      var email = (value ?? string.Empty).Trim().ToLowerInvariant();
      var at = email.IndexOf('@');
      var valid = email.Length is >= 5 and <= 128 && at > 0 && at == email.LastIndexOf('@')
         && email.IndexOf('.', at) > at + 1 && !email.EndsWith('.') && !email.Any(char.IsWhiteSpace);
      if (!valid) throw new DomainException("Informe um e-mail válido.") { Field = "email" };
      return email;
   }
}

public class UserResource : LegacyEntity
{
   private UserResource() { }

   public string UserID { get; private set; } = default!;
   public string ResourceID { get; private set; } = default!;

   public static UserResource Link(string userId, string resourceId) => new() { UserID = userId, ResourceID = resourceId };
}

/// <summary>The key is (user, role), so a user has roles on a single resource at a time.</summary>
public class UserRole : LegacyEntity
{
   private UserRole() { }

   public string UserID { get; private set; } = default!;
   public string ResourceID { get; private set; } = default!;
   public string RoleID { get; private set; } = default!;

   /// <summary>Version 6 expects one row per role up to the granted level.</summary>
   public static IEnumerable<UserRole> Grant(string userId, string resourceId, WorkspaceRole role)
   {
      for (var level = WorkspaceRole.Viewer; level <= role; level++)
         yield return new UserRole { UserID = userId, ResourceID = resourceId, RoleID = level.ToString() };
   }

   public void MoveTo(string resourceId) => ResourceID = resourceId;
}

/// <summary>Not used, mapped to keep the schema of version 6 whole.</summary>
public class LegacyUserToken
{
   private LegacyUserToken() { }

   public string UserID { get; private set; } = default!;
   public string RefreshToken { get; private set; } = default!;
   public DateTime ExpirationDate { get; private set; }
}
