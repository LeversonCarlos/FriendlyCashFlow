using CashFlow.Application.Abstractions;
using CashFlow.Application.Accounts;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

/// <summary>What to change on every selected entry. Only the informed fields are applied.</summary>
public sealed record BulkChanges
{
   /// <summary>Moves the entries to this category. Entries of the other type (income/expense) are skipped.</summary>
   public long? CategoryId { get; init; }

   /// <summary>Removes the category of the entries.</summary>
   public bool ClearCategory { get; init; }
   public long? AccountId { get; init; }
   public bool? Paid { get; init; }

   /// <summary>Pay date used with <see cref="Paid"/> = true; the due date of each entry when omitted.</summary>
   public DateOnly? PayDate { get; init; }
   public DateOnly? DueDate { get; init; }
   public int? ShiftDays { get; init; }
   public int? ShiftMonths { get; init; }

   /// <summary>Replaces the whole description.</summary>
   public string? Text { get; init; }

   /// <summary>Replaces this excerpt of the description by <see cref="ReplaceText"/> (case-insensitive).</summary>
   public string? FindText { get; init; }
   public string? ReplaceText { get; init; }

   /// <summary>Multiplies the value, e.g. 1.1 for a 10% readjustment.</summary>
   public decimal? ValueFactor { get; init; }

   internal bool ChangesDescription => CategoryId is > 0 || ClearCategory || Text is not null || FindText is not null;
   internal bool ChangesDate => DueDate.HasValue || ShiftDays is not (null or 0) || ShiftMonths is not (null or 0);
   internal bool IsEmpty => !ChangesDescription && !ChangesDate && AccountId is null && Paid is null && ValueFactor is null;
}

/// <summary>
/// Applies the same change to many entries at once, atomically. Transfers only accept changes that keep
/// their two legs coherent (date and value); anything else skips them and is reported as a warning.
/// </summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record BulkUpdateEntriesCommand(IReadOnlyList<long> Ids, BulkChanges Changes) : ICommand<BulkResult>
{
   public const int MaxEntries = 5000;
}

internal sealed class BulkUpdateEntriesValidator : IValidator<BulkUpdateEntriesCommand>
{
   public void Validate(BulkUpdateEntriesCommand request, ValidationErrors errors)
   {
      if (request.Ids is null || request.Ids.Count == 0) errors.Add("ids", "Selecione ao menos um lançamento.");
      else if (request.Ids.Count > BulkUpdateEntriesCommand.MaxEntries)
         errors.Add("ids", "Selecione no máximo {0} lançamentos por vez.", BulkUpdateEntriesCommand.MaxEntries);

      var changes = request.Changes;
      if (changes is null || changes.IsEmpty)
      {
         errors.Add("changes", "Informe ao menos uma alteração.");
         return;
      }
      if (changes.CategoryId is > 0 && changes.ClearCategory) errors.Add("changes.categoryId", "Escolha entre definir ou limpar a categoria.");
      if (changes.Text is not null && changes.FindText is not null) errors.Add("changes.text", "Escolha entre substituir a descrição inteira ou um trecho.");
      if (changes.Text is not null && string.IsNullOrWhiteSpace(changes.Text)) errors.Add("changes.text", "Preencha este campo.");
      if (changes.FindText is not null && changes.FindText.Length == 0) errors.Add("changes.findText", "Preencha este campo.");
      if (changes.DueDate.HasValue && (changes.ShiftDays is not (null or 0) || changes.ShiftMonths is not (null or 0)))
         errors.Add("changes.dueDate", "Escolha entre uma data fixa ou deslocar as datas.");
      if (changes.ValueFactor is <= 0 or > 1000) errors.Add("changes.valueFactor", "O fator deve ser maior que zero.");
      if (Math.Abs(changes.ShiftDays ?? 0) > 3660 || Math.Abs(changes.ShiftMonths ?? 0) > 120)
         errors.Add("changes.shiftDays", "Deslocamento acima do limite.");
   }
}

internal sealed class BulkUpdateEntriesHandler(IAppDbContext db, PatternBook patterns, AuditTrail audit, DateConvention dates)
   : IRequestHandler<BulkUpdateEntriesCommand, BulkResult>
{
   public async Task<BulkResult> Handle(BulkUpdateEntriesCommand request, CancellationToken ct)
   {
      var changes = request.Changes;
      var ids = request.Ids.Distinct().ToArray();
      var selected = await db.Entries.LoadByIdsAsync(ids, ct);

      var categories = await db.Categories.ToDictionaryAsync(x => x.CategoryID, ct);
      Category? target = null;
      if (changes.CategoryId is > 0 && !categories.TryGetValue(changes.CategoryId.Value, out target))
         throw Errors.Validation("changes.categoryId", "Categoria não encontrada.");
      if (changes.AccountId.HasValue)
         (await db.Accounts.FirstOrDefaultAsync(x => x.AccountID == changes.AccountId, ct)).InUse("changes.accountId");

      // A transfer moves as a whole: the other leg comes along even when only one was selected.
      var otherLegs = await OtherLegsAsync(selected, ct);
      var skips = new SkipLog();
      var affected = 0;

      foreach (var entry in selected)
      {
         var changed = entry.IsTransfer
            ? ApplyToTransfer(entry, otherLegs.GetValueOrDefault(entry.TransferID!), changes, skips)
            : await ApplyAsync(entry, changes, target, categories, skips, ct);
         if (changed) affected++;
      }

      audit.Record("entry.bulk-update", null, Loc.T("{0} lançamentos alterados em massa", affected));
      return new BulkResult(ids.Length, affected, ids.Length - affected, skips.Warnings(ids.Length - selected.Count));
   }

   private async Task<bool> ApplyAsync(
      Entry entry, BulkChanges changes, Category? target, Dictionary<long, Category> categories, SkipLog skips, CancellationToken ct)
   {
      if (target is not null && target.Type != entry.Type)
      {
         skips.OtherType++;
         return false;
      }

      if (changes.ChangesDescription)
      {
         var text = changes.Text ?? (changes.FindText is null
            ? entry.Text
            : entry.Text.Replace(changes.FindText, changes.ReplaceText ?? string.Empty, StringComparison.CurrentCultureIgnoreCase));
         if (string.IsNullOrWhiteSpace(text)) text = entry.Text;

         var category = changes.ClearCategory ? null
            : target ?? (entry.CategoryID.HasValue ? categories.GetValueOrDefault(entry.CategoryID.Value) : null);
         var patternId = await patterns.ResolveAsync(entry.Kind, category, text.Trim(), ct);
         entry.Describe(text, category, patternId);
      }

      if (changes.ValueFactor is { } factor) entry.ChangeValue(entry.EntryValue * factor);
      if (changes.AccountId is { } accountId) entry.MoveToAccount(accountId);
      if (changes.ChangesDate) entry.Reschedule(NewDueDate(entry.DueDate, changes));

      if (changes.Paid == true) entry.Pay(changes.PayDate.HasValue ? dates.ToStored(changes.PayDate.Value) : entry.DueDate);
      else if (changes.Paid == false) entry.Unpay();
      return true;
   }

   private bool ApplyToTransfer(Entry leg, Entry? otherLeg, BulkChanges changes, SkipLog skips)
   {
      var applicable = changes.ChangesDate || changes.ValueFactor.HasValue;
      if (!applicable)
      {
         skips.Transfers++;
         return false;
      }
      if (changes.ChangesDescription || changes.AccountId.HasValue || changes.Paid.HasValue) skips.TransfersPartially++;

      foreach (var entry in new[] { leg, otherLeg })
      {
         if (entry is null || !skips.Moved.Add(entry.EntryID)) continue;
         if (changes.ValueFactor is { } factor) entry.ChangeValue(entry.EntryValue * factor);
         if (changes.ChangesDate) entry.Reschedule(NewDueDate(entry.DueDate, changes));
      }
      return true;
   }

   private DateTime NewDueDate(DateTime current, BulkChanges changes) => changes.DueDate.HasValue
      ? dates.ToStored(changes.DueDate.Value)
      : current.AddMonths(changes.ShiftMonths ?? 0).AddDays(changes.ShiftDays ?? 0);

   private async Task<Dictionary<string, Entry>> OtherLegsAsync(List<Entry> selected, CancellationToken ct)
   {
      var selectedIds = selected.Select(x => x.EntryID).ToHashSet();
      var transferIds = selected.Where(x => x.IsTransfer).Select(x => x.TransferID!).Distinct().ToArray();
      var legs = new List<Entry>();
      foreach (var chunk in transferIds.Chunk(1000))
         legs.AddRange(await db.Entries.Where(x => x.TransferID != null && chunk.Contains(x.TransferID)).ToListAsync(ct));

      // Keyed by transfer: the leg that was not selected, or any of the two when both were.
      return legs.GroupBy(x => x.TransferID!)
         .ToDictionary(g => g.Key, g => g.FirstOrDefault(x => !selectedIds.Contains(x.EntryID)) ?? g.First());
   }

   private sealed class SkipLog
   {
      public int OtherType, Transfers, TransfersPartially;
      public HashSet<long> Moved { get; } = [];

      public IReadOnlyList<string> Warnings(int notFound)
      {
         var warnings = new List<string>();
         if (notFound > 0) warnings.Add(Loc.T("{0} lançamentos não foram encontrados.", notFound));
         if (OtherType > 0) warnings.Add(Loc.T("{0} lançamentos ignorados: a categoria escolhida é de outro tipo (receita/despesa).", OtherType));
         if (Transfers > 0) warnings.Add(Loc.T("{0} transferências ignoradas: em massa, transferências aceitam apenas mudança de data e de valor.", Transfers));
         if (TransfersPartially > 0) warnings.Add(Loc.T("{0} transferências tiveram apenas data e valor alterados.", TransfersPartially));
         return warnings;
      }
   }
}

internal static class EntryBatches
{
   /// <summary>Loads tracked entries by id, in chunks that stay under the parameter limit of the database.</summary>
   public static async Task<List<Entry>> LoadByIdsAsync(this DbSet<Entry> entries, IReadOnlyCollection<long> ids, CancellationToken ct)
   {
      var result = new List<Entry>(ids.Count);
      foreach (var chunk in ids.Chunk(1000))
         result.AddRange(await entries.Where(x => chunk.Contains(x.EntryID)).ToListAsync(ct));
      return result;
   }
}
