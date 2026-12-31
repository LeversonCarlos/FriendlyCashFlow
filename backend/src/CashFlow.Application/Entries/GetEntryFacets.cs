using CashFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

public sealed record GetEntryFacetsQuery(EntryFilter Filter) : IQuery<EntryFacets>;

public sealed record FacetCount(long Id, int Count);

public sealed record TextCount(string Text, int Count);

public sealed record EntryFacets(IReadOnlyList<FacetCount> Accounts, IReadOnlyList<FacetCount> Categories, int Uncategorized, IReadOnlyList<TextCount> Texts, int Paid, int Pending);

internal sealed class GetEntryFacetsHandler(EntryFilterBuilder filters) : IRequestHandler<GetEntryFacetsQuery, EntryFacets>
{
   public const int MaxTexts = 200;

   public async Task<EntryFacets> Handle(GetEntryFacetsQuery request, CancellationToken ct)
   {
      // Each list ignores its own filter, otherwise its other options would disappear.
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
