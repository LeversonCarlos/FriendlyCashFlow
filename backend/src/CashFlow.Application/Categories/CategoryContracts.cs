using CashFlow.Domain;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Categories;

/// <param name="HierarchyText">Full path, e.g. <c>Moradia / Energia</c>.</param>
/// <param name="Level">Depth in the tree; 0 for top-level categories.</param>
public sealed record CategoryDto(long Id, string Text, EntryType Type, long? ParentId, string HierarchyText, int Level, int EntryCount)
{
   internal static CategoryDto From(Category category, int entryCount = 0) => new(
      category.CategoryID, category.Text, category.Kind, category.ParentID, category.HierarchyText, category.Level, entryCount);
}

public sealed record CategoryInput(string Text, EntryType Type, long? ParentId = null);
