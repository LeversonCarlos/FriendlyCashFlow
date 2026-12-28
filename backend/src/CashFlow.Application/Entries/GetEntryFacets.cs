using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// How the entries a search finds are spread over accounts and over categories, so that the list
/// of each filter can show only what would bring a result, and how many.
/// </summary>
public sealed record GetEntryFacetsQuery(EntryFilter Filter) : IQuery<EntryFacets>;

public sealed record FacetCount(long Id, int Count);

/// <param name="Accounts">Counted without the account filter: choosing another account widens the list.</param>
/// <param name="Categories">Counted without the category filter. Each category counts its own entries, not those of its subcategories.</param>
/// <param name="Uncategorized">Entries without a category, transfers left out.</param>
public sealed record EntryFacets(IReadOnlyList<FacetCount> Accounts, IReadOnlyList<FacetCount> Categories, int Uncategorized);

internal sealed class GetEntryFacetsHandler(EntryFilterBuilder filters) : IRequestHandler<GetEntryFacetsQuery, EntryFacets>
{
   public async Task<EntryFacets> Handle(GetEntryFacetsQuery request, CancellationToken ct)
   {
      // Each list ignores its own filter, as the filters of a spreadsheet do: otherwise ticking
      // one account would empty the list of the others and leave nothing else to tick.
      var anyAccount = await filters.ApplyAsync(request.Filter with { AccountIds = null }, ct);
      var accounts = await anyAccount
         .Where(x => x.AccountID != null)
         .GroupBy(x => x.AccountID!.Value)
         .Select(g => new FacetCount(g.Key, g.Count()))
         .ToListAsync(ct);

      var anyCategory = await filters.ApplyAsync(request.Filter with { CategoryIds = null, Uncategorized = null }, ct);
      var categories = await anyCategory
         .Where(x => x.CategoryID != null)
         .GroupBy(x => x.CategoryID!.Value)
         .Select(g => new FacetCount(g.Key, g.Count()))
         .ToListAsync(ct);
      var uncategorized = await anyCategory.WithoutTransfers().CountAsync(x => x.CategoryID == null, ct);

      return new EntryFacets(accounts, categories, uncategorized);
   }
}
