using CashFlow.Domain.Common;

namespace CashFlow.Domain.Identity;

/// <summary>
/// The tenant: a set of accounts, categories and entries shared by its members (a family, a small business).
/// Its key is the legacy <c>ResourceID</c>, so data created by the previous versions is adopted as is.
/// </summary>
public class Workspace
{
   public const int NameMaxLength = 100;

   private Workspace() { }

   public string ResourceID { get; private set; } = default!;
   public string Name { get; private set; } = default!;
   public string Currency { get; private set; } = "BRL";
   public DateTime CreatedAt { get; private set; }

   public static Workspace Create(string name, string? resourceId = null) => new()
   {
      ResourceID = resourceId ?? Guid.NewGuid().ToString(),
      Name = Require.Text(name, "name", NameMaxLength),
      CreatedAt = DateTime.UtcNow
   };

   public void Rename(string name) => Name = Require.Text(name, "name", NameMaxLength);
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
