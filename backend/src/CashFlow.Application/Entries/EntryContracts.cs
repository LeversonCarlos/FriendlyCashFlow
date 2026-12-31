using CashFlow.Domain;

namespace CashFlow.Application.Entries;

public sealed record EntryDto(
   long Id,
   EntryType Type,
   string Text,
   DateOnly Date,
   DateOnly DueDate,
   DateOnly? PayDate,
   decimal Value,
   decimal SignedValue,
   bool Paid,
   bool Overdue,
   long? AccountId,
   string? AccountText,
   bool AccountActive,
   long? CategoryId,
   string? CategoryText,
   long? RecurrenceId,
   short? RecurrenceItem,
   short? RecurrenceTotal,
   string? TransferId,
   decimal? Balance = null,
   decimal? PaidBalance = null);

public sealed record RecurrenceInput(RecurrenceType Type, int Count, bool SplitTotal = false);

public sealed record EntryInput(
   EntryType Type,
   string Text,
   decimal Value,
   DateOnly DueDate,
   long AccountId,
   long? CategoryId = null,
   bool Paid = false,
   DateOnly? PayDate = null,
   RecurrenceInput? Recurrence = null);

public enum SeriesScope { Single, Future }

public sealed record EntryFilter
{
   public string? Text { get; init; }

   public string[]? Texts { get; init; }
   public long[]? AccountIds { get; init; }

   public const long NoCategory = 0;

   public long[]? CategoryIds { get; init; }
   public EntryType? Type { get; init; }
   public bool? Paid { get; init; }
   public DateOnly? From { get; init; }
   public DateOnly? To { get; init; }
   public decimal? MinValue { get; init; }
   public decimal? MaxValue { get; init; }

   public bool? Transfers { get; init; }

   public bool? Uncategorized { get; init; }
}

public sealed record BulkResult(int Requested, int Affected, int Skipped, IReadOnlyList<string> Warnings);
