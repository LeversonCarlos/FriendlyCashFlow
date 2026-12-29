using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Application.Messaging;
using CashFlow.Domain;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Auditing;

/// <summary>
/// Reverts what audit records changed: what was created is removed, what was removed comes back and
/// what was edited returns to its previous values. Pick records by id, a whole round by its operation id, or both.
/// </summary>
/// <param name="DryRun">Runs everything and rolls back, answering exactly what a real run would do.</param>
[RequireRole(WorkspaceRole.Owner)]
[InteractiveOnly]
[WithoutTransaction] // opens its own unit of work, so a dry run can roll it back
public sealed record UndoAuditCommand(IReadOnlyList<long>? Ids, string? OperationId, bool DryRun = false) : ICommand<UndoResult>
{
   public const int MaxIds = 5000;
}

/// <param name="OperationId">The operation the undo itself was recorded under.</param>
/// <param name="Records">Audit records selected.</param>
/// <param name="Changes">Changes those records carry.</param>
/// <param name="Conflicts">Changes left alone because the record was changed again later, outside the selection.</param>
/// <param name="NotUndoable">Records that keep no previous state (members, tokens, accounts, categories…) or are past the retention of the installation.</param>
/// <param name="Truncated">The list of items was cut; the counters are complete.</param>
public sealed record UndoResult(
   bool DryRun, string OperationId, int Records, int Changes, int Undone, int Conflicts, int NotUndoable, int AlreadyUndone,
   bool Truncated, IReadOnlyList<UndoItemDto> Items);

/// <param name="Outcome"><c>undone</c>, <c>conflict</c> or <c>notUndoable</c>.</param>
/// <param name="Effect">What the undo does to the record: <c>removed</c>, <c>restored</c> or <c>reverted</c>.</param>
/// <param name="Reason">Why it was left alone, in the language of the caller.</param>
public sealed record UndoItemDto(
   long AuditId, string Action, string? Entity, long? EntityId, string? Description, string Outcome, string? Effect, string? Reason);

internal sealed class UndoAuditValidator : IValidator<UndoAuditCommand>
{
   public void Validate(UndoAuditCommand request, ValidationErrors errors)
   {
      if (request.Ids is not { Count: > 0 } && string.IsNullOrWhiteSpace(request.OperationId))
         errors.Add("ids", "Informe os registros ou a operação a desfazer.");
      else if (request.Ids is { Count: > UndoAuditCommand.MaxIds })
         errors.Add("ids", "Envie no máximo {0} registros por vez.", UndoAuditCommand.MaxIds);
   }
}

internal sealed class UndoAuditHandler(
   IAppDbContext db, ICurrentUser user, UnitOfWork unitOfWork, AuditTrail audit, OperationContext operation, PatternBook patterns, DateConvention dates,
   AuditRetention retention)
   : IRequestHandler<UndoAuditCommand, UndoResult>
{
   public Task<UndoResult> Handle(UndoAuditCommand request, CancellationToken ct) =>
      unitOfWork.RunAsync(() => new UndoRun(db, user, audit, operation, patterns, retention, dates.UtcNow).ExecuteAsync(request, ct), ct, commit: !request.DryRun);
}

/// <summary>
/// One execution of the undo. Changes are reverted newest first, each one against the state left by the
/// ones already reverted in this run; a record that no longer is as the audited command left it is a
/// conflict and stays untouched. The two legs of a transfer are reverted together or not at all.
/// </summary>
internal sealed class UndoRun(
   IAppDbContext db, ICurrentUser user, AuditTrail audit, OperationContext operation, PatternBook patterns, AuditRetention retention, DateTime now)
{
   private const int MaxItems = 500;

   private readonly Dictionary<long, Entry> _entries = [];
   private readonly HashSet<Entry> _removed = new(ReferenceEqualityComparer.Instance);
   private readonly Dictionary<long, long> _redirects = [];
   private readonly Dictionary<long, Recurrency?> _series = [];
   private readonly Dictionary<long, (AuditChange Change, RecurrencyState State)> _seriesToRestore = [];
   private readonly List<(AuditChange Change, Entry Entry)> _restored = [];
   private readonly Dictionary<long, int> _undonePerRecord = [];
   private readonly List<UndoItemDto> _items = [];
   private Dictionary<long, AuditLog> _records = [];
   private Dictionary<long, CategoryBudget> _budgets = [];
   private Dictionary<long, Account> _accounts = [];
   private Dictionary<long, Category> _categories = [];
   private int _undone, _conflicts, _notUndoable;

   private sealed record Step(AuditChange Change, string Effect, string? Conflict = null, Func<Task>? Apply = null, bool Deferred = false);

   public async Task<UndoResult> ExecuteAsync(UndoAuditCommand request, CancellationToken ct)
   {
      var ids = request.Ids?.Distinct().ToArray() ?? [];
      var operationId = string.IsNullOrWhiteSpace(request.OperationId) ? null : request.OperationId.Trim();
      var records = await db.AuditLogs
         .Where(x => ids.Contains(x.AuditLogID) || (operationId != null && x.OperationID == operationId))
         .OrderByDescending(x => x.AuditLogID)
         .ToListAsync(ct);
      if (records.Count == 0) throw Errors.NotFound("Registro de auditoria");
      _records = records.ToDictionary(x => x.AuditLogID);

      // Past the retention the before and after are no longer answered for, already let go or not.
      var expired = records.Where(x => x.CanBeUndone && !retention.Holds(x.At)).ToList();
      var changes = new List<AuditChange>();
      foreach (var chunk in records.Except(expired).Select(x => x.AuditLogID).Chunk(1000))
         changes.AddRange(await db.AuditChanges.Where(x => chunk.Contains(x.AuditLogID)).ToListAsync(ct));
      // Newest first; a series that was removed is announced before anything else, so the entries that come back can find it.
      var pending = changes.Where(x => x.UndoneAt is null)
         .OrderByDescending(x => x.EntityType == EntityStates.Recurrence && x.IsRemoval)
         .ThenByDescending(x => x.AuditChangeID)
         .ToList();

      foreach (var record in records.Where(x => x.ChangeCount == 0))
      {
         _notUndoable++;
         Report(new UndoItemDto(record.AuditLogID, record.Action, null, null, record.Summary, "notUndoable", null,
            Loc.T("Este tipo de registro não guarda o estado anterior.")));
      }
      foreach (var record in expired)
      {
         _notUndoable++;
         Report(new UndoItemDto(record.AuditLogID, record.Action, null, null, record.Summary, "notUndoable", null,
            Loc.T("O estado anterior deste registro já não é guardado.")));
      }

      await LoadAsync(pending, ct);
      foreach (var unit in Units(pending))
      {
         var steps = new List<Step>(unit.Count);
         foreach (var change in unit) steps.Add(await PlanAsync(change, ct));

         var blocked = steps.Any(x => x.Conflict is not null);
         foreach (var step in steps)
         {
            if (blocked) Conflict(step, step.Conflict ?? Loc.T("A outra ponta desta transferência não pôde ser desfeita."));
            else
            {
               await step.Apply!();
               if (!step.Deferred) Done(step.Change, step.Effect);
            }
         }
      }
      foreach (var (change, _) in _seriesToRestore.Values)
         Conflict(new Step(change, "restored"), Loc.T("Nenhum lançamento desta série foi restaurado."));

      await db.SaveChangesAsync(ct); // the restored entries now have their new ids
      foreach (var (change, entry) in _restored.Where(x => !_removed.Contains(x.Entry))) change.Undone(now, operation.Id, entry.EntryID);
      foreach (var (recordId, count) in _undonePerRecord) _records[recordId].Undid(count, now, operation.Id);
      if (_undone > 0) audit.Record("audit.undo", operationId, Loc.T("{0} alterações desfeitas, {1} conflitos", _undone, _conflicts));

      return new UndoResult(
         request.DryRun, operation.Id, records.Count, changes.Count, _undone, _conflicts, _notUndoable, changes.Count - pending.Count,
         Truncated: _undone + _conflicts + _notUndoable > _items.Count, _items);
   }

   // ---- what is there now ---------------------------------------------------------------------

   private async Task LoadAsync(List<AuditChange> pending, CancellationToken ct)
   {
      _accounts = await db.Accounts.ToDictionaryAsync(x => x.AccountID, ct);
      _categories = await db.Categories.ToDictionaryAsync(x => x.CategoryID, ct);
      _budgets = await db.CategoryBudgets.ToDictionaryAsync(x => x.CategoryID, ct);

      var entryIds = pending.Where(x => x.EntityType == EntityStates.Entry).Select(x => x.EntityID).Distinct().ToList();
      foreach (var chunk in entryIds.Chunk(2000))
         foreach (var entry in await db.Entries.Where(x => chunk.Contains(x.EntryID)).ToListAsync(ct))
            _entries[entry.EntryID] = entry;

      // Entries that an earlier undo brought back live under a new id.
      foreach (var chunk in entryIds.Where(x => !_entries.ContainsKey(x)).Chunk(2000))
      {
         var redirects = await db.AuditChanges.AsNoTracking()
            .Where(x => x.EntityType == EntityStates.Entry && chunk.Contains(x.EntityID) && x.RestoredAs != null)
            .Select(x => new { x.AuditChangeID, x.EntityID, RestoredAs = x.RestoredAs!.Value })
            .ToListAsync(ct);
         foreach (var redirect in redirects.OrderBy(x => x.AuditChangeID)) _redirects[redirect.EntityID] = redirect.RestoredAs;
      }
   }

   private async Task<Entry?> CurrentEntryAsync(long id, CancellationToken ct)
   {
      if (_entries.TryGetValue(id, out var known)) return _removed.Contains(known) ? null : known;
      if (!_redirects.TryGetValue(id, out var current)) return null;

      for (var hop = 0; hop < 8; hop++)
      {
         var entry = await db.Entries.FirstOrDefaultAsync(x => x.EntryID == current, ct);
         if (entry is not null)
         {
            _entries[id] = entry;
            return entry;
         }
         var next = await RedirectAsync(EntityStates.Entry, current, ct);
         if (next is null) return null;
         current = next.Value;
      }
      return null;
   }

   private Task<long?> RedirectAsync(string entityType, long id, CancellationToken ct) =>
      db.AuditChanges.AsNoTracking()
         .Where(x => x.EntityType == entityType && x.EntityID == id && x.RestoredAs != null)
         .OrderByDescending(x => x.AuditChangeID)
         .Select(x => x.RestoredAs)
         .FirstOrDefaultAsync(ct);

   private async Task<Recurrency?> CurrentSeriesAsync(long id, CancellationToken ct)
   {
      if (_series.TryGetValue(id, out var known)) return known;
      var series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == id, ct);
      if (series is null && await RedirectAsync(EntityStates.Recurrence, id, ct) is { } redirected)
         series = await db.Recurrencies.FirstOrDefaultAsync(x => x.RecurrencyID == redirected, ct);
      return _series[id] = series;
   }

   /// <summary>The two legs of a transfer written by the same command form one unit; everything else stands alone.</summary>
   private static List<List<AuditChange>> Units(List<AuditChange> pending)
   {
      var units = new List<List<AuditChange>>();
      var transfers = new Dictionary<(long, string), List<AuditChange>>();
      foreach (var change in pending)
      {
         var transferId = change.EntityType == EntityStates.Entry
            ? EntityStates.Read<EntryState>(change.After ?? change.Before!).TransferId
            : null;
         if (string.IsNullOrEmpty(transferId))
         {
            units.Add([change]);
            continue;
         }
         if (!transfers.TryGetValue((change.AuditLogID, transferId), out var legs))
         {
            transfers[(change.AuditLogID, transferId)] = legs = [];
            units.Add(legs);
         }
         legs.Add(change);
      }
      return units;
   }

   // ---- planning ------------------------------------------------------------------------------

   private Task<Step> PlanAsync(AuditChange change, CancellationToken ct) => change.EntityType switch
   {
      EntityStates.Entry => PlanEntryAsync(change, ct),
      EntityStates.Recurrence => PlanSeriesAsync(change, ct),
      EntityStates.Budget => Task.FromResult(PlanBudget(change)),
      _ => Task.FromResult(new Step(change, "reverted", Loc.T("Este tipo de registro não guarda o estado anterior.")))
   };

   private async Task<Step> PlanEntryAsync(AuditChange change, CancellationToken ct)
   {
      var before = change.Before is null ? null : EntityStates.Read<EntryState>(change.Before);
      var after = change.After is null ? null : EntityStates.Read<EntryState>(change.After);
      var current = await CurrentEntryAsync(change.EntityID, ct);

      if (after is null)
      {
         if (current is not null) return new Step(change, "restored", Loc.T("O lançamento já existe novamente."));
         return Missing(before!) is { } missing
            ? new Step(change, "restored", missing)
            : new Step(change, "restored", Apply: () => RestoreEntryAsync(change, before!, ct));
      }

      var effect = before is null ? "removed" : "reverted";
      if (current is null) return new Step(change, effect, Loc.T("O lançamento não existe mais."));
      if (!current.Snapshot().Matches(after)) return new Step(change, effect, Loc.T("O lançamento foi alterado depois desta operação."));
      if (before is null)
         return new Step(change, effect, Apply: () =>
         {
            db.Entries.Remove(current);
            _removed.Add(current);
            return Task.CompletedTask;
         });

      return Missing(before) is { } reason
         ? new Step(change, effect, reason)
         : new Step(change, effect, Apply: () => RevertEntryAsync(current, before, after, ct));
   }

   /// <summary>An entry can only go back to an account and a category that still exist.</summary>
   private string? Missing(EntryState state)
   {
      if (state.AccountId is not { } accountId || !_accounts.ContainsKey(accountId)) return Loc.T("A conta deste lançamento não existe mais.");
      if (state.CategoryId is { } categoryId && !_categories.ContainsKey(categoryId)) return Loc.T("A categoria deste lançamento não existe mais.");
      return null;
   }

   private async Task RestoreEntryAsync(AuditChange change, EntryState state, CancellationToken ct)
   {
      var patternId = await PatternAsync(state, ct);
      var seriesId = await SeriesAsync(state.RecurrencyId, patternId, ct);
      var entry = Entry.FromState(user.ResourceId, state, patternId, seriesId);
      db.Entries.Add(entry);
      _entries[change.EntityID] = entry;
      _restored.Add((change, entry));
   }

   private async Task RevertEntryAsync(Entry current, EntryState before, EntryState after, CancellationToken ct)
   {
      var patternId = await PatternAsync(before, ct);
      var seriesId = before.RecurrencyId == after.RecurrencyId ? current.RecurrencyID : await SeriesAsync(before.RecurrencyId, patternId, ct);
      current.RevertTo(before, patternId, seriesId);
   }

   private Task<long?> PatternAsync(EntryState state, CancellationToken ct) =>
      patterns.ResolveAsync((EntryType)state.Type, state.CategoryId is { } id ? _categories[id] : null, state.Text, ct);

   /// <summary>The series an entry goes back to: the one that is there, or the removed one, which comes back with its first entry.</summary>
   private async Task<long?> SeriesAsync(long? id, long? patternId, CancellationToken ct)
   {
      if (id is null) return null;
      if (await CurrentSeriesAsync(id.Value, ct) is { } existing) return existing.RecurrencyID;
      if (patternId is null || !_seriesToRestore.Remove(id.Value, out var removed)) return null;

      var series = Recurrency.FromState(user.ResourceId, removed.State, patternId.Value);
      db.Recurrencies.Add(series);
      await db.SaveChangesAsync(ct); // its entries need the new id
      _series[id.Value] = series;
      Done(removed.Change, "restored", series.RecurrencyID);
      return series.RecurrencyID;
   }

   private async Task<Step> PlanSeriesAsync(AuditChange change, CancellationToken ct)
   {
      var current = await CurrentSeriesAsync(change.EntityID, ct);
      if (change.IsRemoval)
      {
         if (current is not null) return new Step(change, "restored", Loc.T("A série já existe novamente."));
         var state = EntityStates.Read<RecurrencyState>(change.Before!);
         return new Step(change, "restored", Deferred: true, Apply: () =>
         {
            _seriesToRestore[change.EntityID] = (change, state);
            return Task.CompletedTask;
         });
      }

      var after = EntityStates.Read<RecurrencyState>(change.After!);
      if (change.IsCreation)
      {
         if (current is null) return new Step(change, "removed", Apply: () => Task.CompletedTask);
         var gone = _removed.Select(x => x.EntryID).ToHashSet();
         var remaining = await db.Entries.Where(x => x.RecurrencyID == current.RecurrencyID).Select(x => x.EntryID).ToListAsync(ct);
         if (remaining.Any(x => !gone.Contains(x))) return new Step(change, "removed", Loc.T("A série ainda tem lançamentos."));
         return new Step(change, "removed", Apply: () =>
         {
            db.Recurrencies.Remove(current);
            _series[change.EntityID] = null;
            return Task.CompletedTask;
         });
      }

      if (current is null) return new Step(change, "reverted", Loc.T("A série não existe mais."));
      if (!current.Snapshot().Matches(after)) return new Step(change, "reverted", Loc.T("A série foi alterada depois desta operação."));
      var before = EntityStates.Read<RecurrencyState>(change.Before!);
      return new Step(change, "reverted", Apply: async () =>
      {
         var patternExists = await db.Patterns.AnyAsync(x => x.PatternID == before.PatternId, ct);
         current.RevertTo(before, patternExists ? before.PatternId : current.PatternID);
      });
   }

   private Step PlanBudget(AuditChange change)
   {
      var categoryId = change.EntityID;
      var current = _budgets.GetValueOrDefault(categoryId);
      if (change.IsRemoval)
      {
         if (current is not null) return new Step(change, "restored", Loc.T("Já existe um orçamento para esta categoria."));
         if (!_categories.ContainsKey(categoryId)) return new Step(change, "restored", Loc.T("A categoria deste orçamento não existe mais."));
         var value = EntityStates.Read<BudgetState>(change.Before!).Value;
         return new Step(change, "restored", Apply: () =>
         {
            var budget = CategoryBudget.For(user.ResourceId, categoryId, value);
            db.CategoryBudgets.Add(budget);
            _budgets[categoryId] = budget;
            return Task.CompletedTask;
         });
      }

      var effect = change.IsCreation ? "removed" : "reverted";
      if (current is null) return new Step(change, effect, Loc.T("O orçamento não existe mais."));
      if (current.Value != EntityStates.Read<BudgetState>(change.After!).Value)
         return new Step(change, effect, Loc.T("O orçamento foi alterado depois desta operação."));
      if (change.IsCreation)
         return new Step(change, effect, Apply: () =>
         {
            db.CategoryBudgets.Remove(current);
            _budgets.Remove(categoryId);
            return Task.CompletedTask;
         });

      var previous = EntityStates.Read<BudgetState>(change.Before!).Value;
      return new Step(change, effect, Apply: () =>
      {
         current.Change(previous);
         return Task.CompletedTask;
      });
   }

   // ---- bookkeeping ---------------------------------------------------------------------------

   private void Done(AuditChange change, string effect, long? restoredAs = null)
   {
      change.Undone(now, operation.Id, restoredAs);
      _undonePerRecord[change.AuditLogID] = _undonePerRecord.GetValueOrDefault(change.AuditLogID) + 1;
      _undone++;
      Report(Item(change, "undone", effect, null));
   }

   private void Conflict(Step step, string reason)
   {
      _conflicts++;
      Report(Item(step.Change, "conflict", step.Effect, reason), always: _conflicts <= MaxItems);
   }

   private void Report(UndoItemDto item, bool always = false)
   {
      if (always || _items.Count < MaxItems) _items.Add(item);
   }

   private UndoItemDto Item(AuditChange change, string outcome, string effect, string? reason) =>
      new(change.AuditLogID, _records[change.AuditLogID].Action, change.EntityType, change.EntityID, Describe(change), outcome, effect, reason);

   private string Describe(AuditChange change)
   {
      switch (change.EntityType)
      {
         case EntityStates.Entry:
            var entry = EntityStates.Read<EntryState>(change.After ?? change.Before!);
            var signed = entry.Type == (short)EntryType.Income ? entry.Value : -entry.Value;
            return $"{entry.Text} · {Loc.Money(signed)} · {Loc.Date(entry.DueDate)}";
         case EntityStates.Budget:
            var budget = EntityStates.Read<BudgetState>(change.After ?? change.Before!);
            var name = _categories.TryGetValue(change.EntityID, out var category) ? category.HierarchyText : Loc.T("Categoria");
            return $"{name} · {Loc.Money(budget.Value)}";
         default:
            var series = EntityStates.Read<RecurrencyState>(change.After ?? change.Before!);
            return $"{Loc.T("Série de lançamentos")} · {Loc.Money(series.Value)}";
      }
   }
}
