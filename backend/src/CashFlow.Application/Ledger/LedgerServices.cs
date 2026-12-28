using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;
using CashFlow.Domain;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Ledger;

/// <summary>
/// Appends business events to the audit trail of the workspace. Saved with the unit of work, which
/// also hands over what the command changed so it can be reverted later.
/// </summary>
public sealed class AuditTrail(IAppDbContext db, ICurrentUser user, OperationContext operation)
{
   private AuditLog? _last;

   public void Record(string action, object? entityId = null, string? summary = null)
   {
      _last = AuditLog.Record(
         user.ResourceId, user.ActorType, user.ActorId, user.ActorName, action, entityId?.ToString(), summary, operation.Id, operation.Note);
      db.AuditLogs.Add(_last);
   }

   /// <summary>Keeps the before/after mementos under the event the command recorded. Work nobody recorded leaves no mementos.</summary>
   internal async Task KeepAsync(IReadOnlyList<RecordedChange> changes, CancellationToken ct)
   {
      var record = _last;
      _last = null;
      if (record is null || changes.Count == 0) return;

      record.Carries(changes.Count);
      foreach (var change in changes)
         db.AuditChanges.Add(AuditChange.Of(record.ResourceID, record.AuditLogID, change.EntityType, change.EntityId, change.Before, change.After));
      await db.SaveChangesAsync(ct);
   }
}

/// <summary>
/// Accounts and categories of the workspace by id, including removed ones, so that history
/// pointing to them still shows a name. Loaded once per request.
/// </summary>
public sealed class Lookups(IAppDbContext db, ICurrentUser user)
{
   private Dictionary<long, Account>? _accounts;
   private Dictionary<long, Category>? _categories;

   public async Task<Dictionary<long, Account>> AccountsAsync(CancellationToken ct = default) =>
      _accounts ??= await db.Accounts.IgnoreQueryFilters().AsNoTracking()
         .Where(x => x.ResourceID == user.ResourceId).ToDictionaryAsync(x => x.AccountID, ct);

   public async Task<Dictionary<long, Category>> CategoriesAsync(CancellationToken ct = default) =>
      _categories ??= await db.Categories.IgnoreQueryFilters().AsNoTracking()
         .Where(x => x.ResourceID == user.ResourceId).ToDictionaryAsync(x => x.CategoryID, ct);

   /// <summary>Which of the given series have no end: their entries are numbered only as far as they were scheduled.</summary>
   public async Task<HashSet<long>> OpenSeriesAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default) =>
      ids.Count == 0 ? [] : [.. await db.Recurrencies.AsNoTracking().Where(x => ids.Contains(x.RecurrencyID) && x.Count == 0).Select(x => x.RecurrencyID).ToListAsync(ct)];
}

/// <summary>Finds or creates the pattern (remembered description + category) of an entry.</summary>
public sealed class PatternBook(IAppDbContext db, ICurrentUser user)
{
   private readonly Dictionary<(EntryType Type, long CategoryId, string Text), Pattern> _known = [];

   /// <summary>Uncategorised entries have no pattern.</summary>
   public async Task<long?> ResolveAsync(EntryType type, Category? category, string text, CancellationToken ct = default)
   {
      if (category is null) return null;
      var key = (type, category.CategoryID, text.ToUpperInvariant());
      if (_known.TryGetValue(key, out var pattern)) return pattern.PatternID;

      pattern = await db.Patterns.FirstOrDefaultAsync(x => x.Type == (short)type && x.CategoryID == category.CategoryID && x.Text == text, ct);
      if (pattern is null)
      {
         pattern = Pattern.Remember(user.ResourceId, type, category.CategoryID, text);
         db.Patterns.Add(pattern);
         await db.SaveChangesAsync(ct); // the entries being written need its id
      }
      _known[key] = pattern;
      return pattern.PatternID;
   }
}
