using CashFlow.Application.Abstractions;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>Finds entries across the whole history of the workspace.</summary>
/// <param name="Sort"><c>-date</c> (default), <c>date</c>, <c>value</c>, <c>-value</c>, <c>text</c> or <c>-text</c>.</param>
public sealed record SearchEntriesQuery(EntryFilter Filter, int Page = 1, int PageSize = 100, string? Sort = null) : IQuery<EntrySearchResult>;

/// <param name="Total">Entries matching the filter, regardless of paging.</param>
/// <param name="Income">Sum of the matching income entries.</param>
/// <param name="Expense">Sum of the matching expense entries, as a positive amount.</param>
public sealed record EntrySearchResult(IReadOnlyList<EntryDto> Items, int Page, int PageSize, int Total, decimal Income, decimal Expense);

internal sealed class SearchEntriesHandler(EntryFilterBuilder filters, EntryMapper mapper) : IRequestHandler<SearchEntriesQuery, EntrySearchResult>
{
   private const int MaxPageSize = 500;

   public async Task<EntrySearchResult> Handle(SearchEntriesQuery request, CancellationToken ct)
   {
      var page = Math.Max(1, request.Page);
      var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);
      var query = await filters.ApplyAsync(request.Filter, ct);

      var totals = await query
         .GroupBy(x => x.Type)
         .Select(g => new { Type = g.Key, Count = g.Count(), Sum = g.Sum(x => x.EntryValue) })
         .ToListAsync(ct);

      var ordered = request.Sort switch
      {
         "date" => query.OrderBy(x => x.SearchDate).ThenBy(x => x.EntryID),
         "value" => query.OrderBy(x => x.EntryValue).ThenBy(x => x.EntryID),
         "-value" => query.OrderByDescending(x => x.EntryValue).ThenBy(x => x.EntryID),
         "text" => query.OrderBy(x => x.Text).ThenBy(x => x.SearchDate),
         "-text" => query.OrderByDescending(x => x.Text).ThenByDescending(x => x.SearchDate),
         _ => query.OrderByDescending(x => x.SearchDate).ThenByDescending(x => x.EntryID)
      };
      var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

      return new EntrySearchResult(
         await mapper.MapAsync(items, ct), page, pageSize,
         Total: totals.Sum(x => x.Count),
         Income: totals.Where(x => x.Type == (short)EntryType.Income).Sum(x => x.Sum),
         Expense: totals.Where(x => x.Type == (short)EntryType.Expense).Sum(x => x.Sum));
   }
}
