using CashFlow.Domain;

namespace CashFlow.Application.Entries;

/// <param name="Date">Effective date: the pay date when paid, the due date otherwise.</param>
/// <param name="Value">Amount, always positive.</param>
/// <param name="SignedValue">Amount with sign: negative for expenses.</param>
/// <param name="AccountActive">False when the account was taken out of use: the entry stays on the lists and out of figures and charts.</param>
/// <param name="RecurrenceTotal">How many entries the series has; absent when the series has no end.</param>
/// <param name="Balance">Month view only: running balance counting paid and unpaid entries.</param>
/// <param name="PaidBalance">Month view only: running balance counting paid entries only.</param>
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

/// <param name="Type">How often the entry repeats.</param>
/// <param name="Count">Occurrences including the first; 0 creates an open-ended series, kept scheduled three months ahead.</param>
/// <param name="SplitTotal">The informed value is the total of the purchase and is divided between the installments.</param>
public sealed record RecurrenceInput(RecurrenceType Type, int Count, bool SplitTotal = false);

/// <param name="Value">Amount, always positive; the sign comes from <paramref name="Type"/>.</param>
/// <param name="PayDate">Used when <paramref name="Paid"/> is true; defaults to the due date.</param>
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

/// <summary>Whether a change reaches only one entry or also the following unpaid entries of its series.</summary>
public enum SeriesScope { Single, Future }

/// <summary>Filters shared by the search and the export.</summary>
public sealed record EntryFilter
{
   /// <summary>Words that must all appear in the description.</summary>
   public string? Text { get; init; }

   /// <summary>Whole descriptions to include, as ticked in the list of a column.</summary>
   public string[]? Texts { get; init; }
   public long[]? AccountIds { get; init; }

   /// <summary>Stands in the list of categories for "entries without a category".</summary>
   public const long NoCategory = 0;

   /// <summary>Categories to include; subcategories come along. <see cref="NoCategory"/> adds the entries that have none.</summary>
   public long[]? CategoryIds { get; init; }
   public EntryType? Type { get; init; }
   public bool? Paid { get; init; }
   public DateOnly? From { get; init; }
   public DateOnly? To { get; init; }
   public decimal? MinValue { get; init; }
   public decimal? MaxValue { get; init; }

   /// <summary>true: only transfers; false: hide transfers; omitted: both.</summary>
   public bool? Transfers { get; init; }

   /// <summary>true: only entries without category (transfers excluded).</summary>
   public bool? Uncategorized { get; init; }
}

public sealed record BulkResult(int Requested, int Affected, int Skipped, IReadOnlyList<string> Warnings);
