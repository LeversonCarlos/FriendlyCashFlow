using CashFlow.Domain.Common;

namespace CashFlow.Domain.Identity;

/// <summary>The key is the ResourceID of version 6.</summary>
public class Workspace
{
   public const int NameMaxLength = 100;

   private Workspace() { }

   public string ResourceID { get; private set; } = default!;
   public string Name { get; private set; } = default!;

   public string Currency { get; private set; } = default!;
   public DateTime CreatedAt { get; private set; }

   public static Workspace Create(string name, string currency, string? resourceId = null) => new()
   {
      ResourceID = resourceId ?? Guid.NewGuid().ToString(),
      Name = Require.Text(name, "name", NameMaxLength),
      Currency = CurrencyCode(currency),
      CreatedAt = DateTime.UtcNow
   };

   public void Rename(string name) => Name = Require.Text(name, "name", NameMaxLength);

   public void ChangeCurrency(string currency) => Currency = CurrencyCode(currency);

   private static string CurrencyCode(string? value)
   {
      var code = (value ?? string.Empty).Trim().ToUpperInvariant();
      if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper)) throw new DomainException("Moeda inválida.") { Field = "currency" };
      return code;
   }
}

public class WorkspaceMember
{
   private WorkspaceMember() { }

   public string ResourceID { get; private set; } = default!;
   public string UserID { get; private set; } = default!;
   public short Role { get; private set; }
   public DateTime CreatedAt { get; private set; }

   public WorkspaceRole Level => (WorkspaceRole)Role;
   public bool IsOwner => Level == WorkspaceRole.Owner;

   public static WorkspaceMember Join(string resourceId, string userId, WorkspaceRole role)
   {
      var member = new WorkspaceMember { ResourceID = resourceId, UserID = userId, CreatedAt = DateTime.UtcNow };
      member.ChangeRole(role);
      return member;
   }

   public void ChangeRole(WorkspaceRole role)
   {
      if (role is not (WorkspaceRole.Viewer or WorkspaceRole.Editor or WorkspaceRole.Owner))
         throw new DomainException("Papel inválido.") { Field = "role" };
      Role = (short)role;
   }
}
