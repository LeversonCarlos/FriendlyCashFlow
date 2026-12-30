using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>
/// How the entries a search finds are spread over accounts, categories, descriptions and paid or
/// still open, so that the list of each filter can show only what would bring a result, and how many.
/// </summary>
public sealed record GetEntryFacetsQuery(EntryFilter Filter) : IQuery<EntryFacets>;

public sealed record FacetCount(long Id, int Count);

public sealed record TextCount(string Text, int Count);

/// <param name="Accounts">Counted without the account filter: choosing another account widens the list.</param>
/// <param name="Categories">Counted without the category filter. Each category counts its own entries, not those of its subcategories.</param>
/// <param name="Uncategorized">Entries without a category, transfers left out.</param>
/// <param name="Texts">Counted without the filter of whole descriptions. The ones with the most entries, up to <see cref="GetEntryFacetsHandler.MaxTexts"/>.</param>
/// <param name="Paid">Counted, as <paramref name="Pending"/> is, without the filter of paid or open.</param>
public sealed record EntryFacets(IReadOnlyList<FacetCount> Accounts, IReadOnlyList<FacetCount> Categories, int Uncategorized, IReadOnlyList<TextCount> Texts, int Paid, int Pending);

internal sealed class GetEntryFacetsHandler(EntryFilterBuilder filters) : IRequestHandler<GetEntryFacetsQuery, EntryFacets>
{
   /// <summary>People repeat descriptions, but a long history still has thousands: the list is for the common ones.</summary>
   public const int MaxTexts = 200;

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

      var anyText = await filters.ApplyAsync(request.Filter with { Texts = null }, ct);
      var texts = await anyText
         .GroupBy(x => x.Text)
         .Select(g => new { Text = g.Key, Count = g.Count() })
         .OrderByDescending(x => x.Count).ThenBy(x => x.Text)
         .Take(MaxTexts)
         .ToListAsync(ct);

      var anyState = await filters.ApplyAsync(request.Filter with { Paid = null }, ct);
      var paid = await anyState.CountAsync(x => x.Paid, ct);
      var pending = await anyState.CountAsync(x => !x.Paid, ct);

      return new EntryFacets(accounts, categories, uncategorized, [.. texts.Select(x => new TextCount(x.Text, x.Count))], paid, pending);
   }
}
