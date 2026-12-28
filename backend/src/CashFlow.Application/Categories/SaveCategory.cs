using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Categories;

[RequireRole(WorkspaceRole.Editor)]
public sealed record CreateCategoryCommand(CategoryInput Category) : ICommand<CategoryDto>;

/// <summary>Renames a category and/or moves it under another parent. The type cannot change.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record UpdateCategoryCommand(long Id, CategoryInput Category) : ICommand<CategoryDto>;

internal sealed class CreateCategoryHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit)
   : IRequestHandler<CreateCategoryCommand, CategoryDto>
{
   public async Task<CategoryDto> Handle(CreateCategoryCommand request, CancellationToken ct)
   {
      var input = request.Category;
      var parent = await CategoryRules.FindParentAsync(db, input.ParentId, ct);
      var category = Category.Create(user.ResourceId, input.Type, input.Text, parent);
      await CategoryRules.EnsureUniqueAmongSiblingsAsync(db, category, ct);

      db.Categories.Add(category);
      await db.SaveChangesAsync(ct);
      audit.Record("category.create", category.CategoryID, category.HierarchyText);
      return CategoryDto.From(category);
   }
}

internal sealed class UpdateCategoryHandler(IAppDbContext db, AuditTrail audit) : IRequestHandler<UpdateCategoryCommand, CategoryDto>
{
   public async Task<CategoryDto> Handle(UpdateCategoryCommand request, CancellationToken ct)
   {
      var input = request.Category;
      var family = await db.Categories.ToListAsync(ct);
      var category = family.FirstOrDefault(x => x.CategoryID == request.Id) ?? throw Errors.NotFound("Categoria");
      if (input.Type != category.Kind) throw Errors.Validation("type", "O tipo de uma categoria não pode ser alterado.");

      var parent = await CategoryRules.FindParentAsync(db, input.ParentId, ct);
      if (parent is not null && CategoryTree.WithDescendants(family, [category.CategoryID]).Contains(parent.CategoryID))
         throw Errors.Validation("parentId", "Uma categoria não pode ficar dentro dela mesma ou de uma subcategoria sua.");

      category.Place(input.Text, parent);
      await CategoryRules.EnsureUniqueAmongSiblingsAsync(db, category, ct);
      Cascade(category);

      audit.Record("category.update", category.CategoryID, category.HierarchyText);
      var entryCount = await db.Entries.CountAsync(x => x.CategoryID == category.CategoryID, ct);
      return CategoryDto.From(category, entryCount);

      // Every descendant stores its full path, so a rename or move travels down the tree.
      void Cascade(Category ancestor)
      {
         foreach (var child in family.Where(x => x.ParentID == ancestor.CategoryID))
         {
            child.FollowParent(ancestor);
            Cascade(child);
         }
      }
   }
}

internal static class CategoryRules
{
   public static async Task<Category?> FindParentAsync(IAppDbContext db, long? parentId, CancellationToken ct)
   {
      if (parentId is null or 0) return null;
      return await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == parentId, ct)
         ?? throw Errors.Validation("parentId", "Categoria pai não encontrada.");
   }

   public static async Task EnsureUniqueAmongSiblingsAsync(IAppDbContext db, Category category, CancellationToken ct)
   {
      var duplicated = await db.Categories.AnyAsync(x =>
         x.CategoryID != category.CategoryID && x.Type == category.Type && x.ParentID == category.ParentID && x.Text == category.Text, ct);
      if (duplicated) throw Errors.Conflict("Já existe uma categoria com este nome neste nível.");
   }
}
