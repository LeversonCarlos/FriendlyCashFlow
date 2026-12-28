using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Identity;

/// <summary>
/// Knows which workspaces a user belongs to. Also bridges the two models of tenancy: the application keeps
/// memberships in its own tables and mirrors the selected one into the legacy tables, so the
/// previous version keeps working on the same database.
/// </summary>
public sealed class WorkspaceDirectory(IAppDbContext db, CurrentUser session)
{
   /// <summary>The membership the user works on: the selected workspace, else any other, else a brand-new one.</summary>
   public async Task<WorkspaceMember> EnterAsync(User user, CancellationToken ct)
   {
      await AdoptLegacyResourcesAsync(user, ct);
      var memberships = await db.WorkspaceMembers.Where(x => x.UserID == user.UserID).OrderBy(x => x.CreatedAt).ToListAsync(ct);
      var member = memberships.FirstOrDefault(x => x.ResourceID == user.SelectedResourceID)
         ?? memberships.FirstOrDefault()
         ?? await CreateAsync(user, Loc.T("Minhas finanças"), ct);

      await SelectAsync(user, member, ct);
      return member;
   }

   /// <summary>Creates a workspace owned by the user, with a starter set of accounts and categories.</summary>
   public async Task<WorkspaceMember> CreateAsync(User user, string name, CancellationToken ct, string? currency = null)
   {
      var workspace = Workspace.Create(name, currency ?? Loc.Currency);
      var member = WorkspaceMember.Join(workspace.ResourceID, user.UserID, WorkspaceRole.Owner);
      db.Workspaces.Add(workspace);
      db.WorkspaceMembers.Add(member);

      // From here on the request acts inside the new workspace, which is what lets it be seeded.
      session.SignIn(user.UserID, user.Text, workspace.ResourceID, WorkspaceRole.Owner);
      await SeedAsync(workspace.ResourceID, ct);
      return member;
   }

   /// <summary>Makes the workspace the selected one, here and in the tables the previous version reads.</summary>
   public async Task SelectAsync(User user, WorkspaceMember member, CancellationToken ct)
   {
      user.SelectWorkspace(member.ResourceID);
      if (!await db.UserResources.AnyAsync(x => x.UserID == user.UserID && x.ResourceID == member.ResourceID, ct))
         db.UserResources.Add(UserResource.Link(user.UserID, member.ResourceID));

      // The legacy key is (user, role): the rows are moved to the selected workspace rather than recreated.
      var current = await db.UserRoles.Where(x => x.UserID == user.UserID).ToListAsync(ct);
      foreach (var granted in UserRole.Grant(user.UserID, member.ResourceID, member.Level))
      {
         var existing = current.FirstOrDefault(x => x.RoleID == granted.RoleID);
         if (existing is null) db.UserRoles.Add(granted);
         else
         {
            existing.MoveTo(member.ResourceID);
            current.Remove(existing);
         }
      }
      db.UserRoles.RemoveRange(current);
      await db.SaveChangesAsync(ct);
   }

   /// <summary>First sign-in of a user of the previous version: their resources become workspaces, with the data they already hold.</summary>
   private async Task AdoptLegacyResourcesAsync(User user, CancellationToken ct)
   {
      if (await db.WorkspaceMembers.AnyAsync(x => x.UserID == user.UserID, ct)) return;
      var resourceIds = await db.UserResources.Where(x => x.UserID == user.UserID).Select(x => x.ResourceID).ToListAsync(ct);
      if (resourceIds.Count == 0) return;

      var roles = await db.UserRoles.Where(x => x.UserID == user.UserID).ToListAsync(ct);
      var known = await db.Workspaces.Where(x => resourceIds.Contains(x.ResourceID)).Select(x => x.ResourceID).ToListAsync(ct);
      foreach (var resourceId in resourceIds)
      {
         if (!known.Contains(resourceId)) db.Workspaces.Add(Workspace.Create(Loc.T("Finanças de {0}", user.Text), Loc.Currency, resourceId));
         var role = roles.Where(x => x.ResourceID == resourceId && Enum.TryParse<WorkspaceRole>(x.RoleID, out _))
            .Select(x => Enum.Parse<WorkspaceRole>(x.RoleID)).DefaultIfEmpty(WorkspaceRole.Owner).Max();
         db.WorkspaceMembers.Add(WorkspaceMember.Join(resourceId, user.UserID, role));
      }
      await db.SaveChangesAsync(ct);
   }

   private async Task SeedAsync(string resourceId, CancellationToken ct)
   {
      db.Accounts.AddRange(
         Account.Open(resourceId, Loc.T("Carteira"), AccountType.General),
         Account.Open(resourceId, Loc.T("Conta corrente"), AccountType.Bank));

      var groups = new (EntryType Type, string Name, string[] Children)[]
      {
         (EntryType.Income, "Salário", []),
         (EntryType.Income, "Outras receitas", []),
         (EntryType.Expense, "Moradia", ["Aluguel", "Energia", "Água", "Internet"]),
         (EntryType.Expense, "Alimentação", ["Mercado", "Restaurantes"]),
         (EntryType.Expense, "Transporte", ["Combustível", "Transporte público"]),
         (EntryType.Expense, "Saúde", []),
         (EntryType.Expense, "Educação", []),
         (EntryType.Expense, "Lazer", []),
         (EntryType.Expense, "Outras despesas", [])
      };
      var parents = groups.Select(x => (Group: x, Category: Category.Create(resourceId, x.Type, Loc.T(x.Name), null))).ToList();
      db.Categories.AddRange(parents.Select(x => x.Category));
      await db.SaveChangesAsync(ct); // children need the ids of their parents

      foreach (var (group, parent) in parents)
         db.Categories.AddRange(group.Children.Select(child => Category.Create(resourceId, group.Type, Loc.T(child), parent)));
   }
}
