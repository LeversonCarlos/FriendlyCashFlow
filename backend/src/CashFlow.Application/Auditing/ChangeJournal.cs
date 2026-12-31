using System.Text.Json;
using System.Text.RegularExpressions;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Ledger;

namespace CashFlow.Application.Auditing;

public sealed partial class OperationContext
{
   private string? _id;

   public string Id => _id ??= Guid.NewGuid().ToString("N");
   public string? Note { get; private set; }

   public void Use(string? id, string? note)
   {
      if (!string.IsNullOrEmpty(id)) _id = id;
      Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
   }

   public static bool IsValidId(string value) => ValidId().IsMatch(value);

   public static bool IsValidNote(string value) => value.Length <= AuditLog.OperationNoteMaxLength;

   [GeneratedRegex(@"^[A-Za-z0-9._-]{1,64}$")]
   private static partial Regex ValidId();
}

public sealed record RecordedChange(string EntityType, long EntityId, string? Before, string? After);

public sealed class ChangeJournal
{
   private readonly Dictionary<object, Tracked> _tracked = new(ReferenceEqualityComparer.Instance);
   private readonly List<Tracked> _order = [];
   private readonly List<(Tracked Change, object Entity, bool Removed)> _saving = [];

   public static bool Follows(object entity) => entity is Entry or Recurrency or CategoryBudget;

   public void Notice(object entity, Func<object>? original, bool removed)
   {
      if (!_tracked.TryGetValue(entity, out var change))
      {
         var before = original?.Invoke();
         change = new Tracked(EntityStates.TypeOf(entity))
         {
            Id = before is null ? 0 : EntityStates.IdOf(before),
            Before = before is null ? null : EntityStates.Json(before)
         };
         _tracked[entity] = change;
         _order.Add(change);
      }
      _saving.Add((change, entity, removed));
   }

   public void Saved()
   {
      foreach (var (change, entity, removed) in _saving)
      {
         change.After = removed ? null : EntityStates.Json(entity);
         if (!removed) change.Id = EntityStates.IdOf(entity);
      }
      _saving.Clear();
   }

   public IReadOnlyList<RecordedChange> Drain()
   {
      var changes = _order.Where(x => x.Before != x.After).Select(x => new RecordedChange(x.EntityType, x.Id, x.Before, x.After)).ToList();
      _tracked.Clear();
      _order.Clear();
      _saving.Clear();
      return changes;
   }

   private sealed class Tracked(string entityType)
   {
      public string EntityType { get; } = entityType;
      public long Id { get; set; }
      public string? Before { get; set; }
      public string? After { get; set; }
   }
}

public static class EntityStates
{
   public const string Entry = "entry";
   public const string Recurrence = "recurrence";
   public const string Budget = "budget";

   private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

   public static string TypeOf(object entity) => entity switch
   {
      Domain.Ledger.Entry => Entry,
      Recurrency => Recurrence,
      CategoryBudget => Budget,
      _ => throw new ArgumentException($"{entity.GetType().Name} is not followed by the audit trail.")
   };

   public static long IdOf(object entity) => entity switch
   {
      Domain.Ledger.Entry entry => entry.EntryID,
      Recurrency series => series.RecurrencyID,
      CategoryBudget budget => budget.CategoryID,
      _ => 0
   };

   public static string Json(object entity) => entity switch
   {
      Domain.Ledger.Entry entry => JsonSerializer.Serialize(entry.Snapshot(), Options),
      Recurrency series => JsonSerializer.Serialize(series.Snapshot(), Options),
      CategoryBudget budget => JsonSerializer.Serialize(budget.Snapshot(), Options),
      _ => throw new ArgumentException($"{entity.GetType().Name} is not followed by the audit trail.")
   };

   public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
}
