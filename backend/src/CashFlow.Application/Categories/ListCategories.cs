using CashFlow.Application.Abstractions;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Categories;

/// <param name="Type">Restricts the list to expense or income categories; both when omitted.</param>
public sealed record ListCategoriesQuery(EntryType? Type = null) : IQuery<IReadOnlyList<CategoryDto>>;

internal sealed class ListCategoriesHandler(IAppDbContext db) : IRequestHandler<ListCategoriesQuery, IReadOnlyList<CategoryDto>>
{
   public async Task<IReadOnlyList<CategoryDto>> Handle(ListCategoriesQuery request, CancellationToken ct)
   {
      var filter = request.Type is EntryType.Expense or EntryType.Income ? (short?)request.Type : null;
      var categories = await db.Categories.AsNoTracking()
         .Where(x => filter == null || x.Type == filter)
         .OrderBy(x => x.Type).ThenBy(x => x.HierarchyText)
         .ToListAsync(ct);
      var entryCounts = await db.Entries.AsNoTracking()
         .Where(x => x.CategoryID != null)
         .GroupBy(x => x.CategoryID!.Value)
         .Select(g => new { CategoryID = g.Key, Count = g.Count() })
         .ToDictionaryAsync(x => x.CategoryID, x => x.Count, ct);

      return [.. categories.Select(x => CategoryDto.From(x, entryCounts.GetValueOrDefault(x.CategoryID)))];
   }
}
