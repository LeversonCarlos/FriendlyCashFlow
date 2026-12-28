using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

/// <summary>
/// One movement of money on an account: an expense, an income, or one leg of a transfer.
/// The entry keeps its own derived columns (<see cref="SearchDate"/>, <see cref="Sorting"/>)
/// consistent; aggregates that span several entries are rebuilt by the ledger reconciliation.
/// </summary>
public class Entry : LegacyEntity, ITenantOwned
{
   public const int TextMaxLength = 500;

   private Entry() { }

   public long EntryID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public short Type { get; private set; }
   public long? AccountID { get; private set; }

   /// <summary>Effective date: the pay date when paid, the due date otherwise. Drives ordering and balances.</summary>
   public DateTime SearchDate { get; private set; }
   public string Text { get; private set; } = default!;
   public long? CategoryID { get; private set; }
   public long? PatternID { get; private set; }
   public long? RecurrencyID { get; private set; }
   public short? RecurrencyItem { get; private set; }
   public short? RecurrencyTotal { get; private set; }

   /// <summary>Shared by the two legs (expense + income) of a transfer between accounts.</summary>
   public string? TransferID { get; private set; }
   public DateTime DueDate { get; private set; }

   /// <summary>Always positive; the sign comes from <see cref="Type"/>.</summary>
   public decimal EntryValue { get; private set; }
   public bool Paid { get; private set; }
   public DateTime? PayDate { get; private set; }
   public decimal Sorting { get; private set; }

   public EntryType Kind => (EntryType)Type;
   public decimal SignedValue => Kind == EntryType.Income ? EntryValue : -EntryValue;
   public bool IsTransfer => !string.IsNullOrEmpty(TransferID);

   public static Entry Create(string resourceId, EntryType type, string text, decimal value, DateTime dueDate, long accountId)
   {
      if (type is not (EntryType.Expense or EntryType.Income))
         throw new DomainException("Tipo inválido: use expense ou income.") { Field = "type" };
      var entry = new Entry
      {
         ResourceID = resourceId,
         Type = (short)type,
         Text = Require.Text(text, "text", TextMaxLength),
         EntryValue = Require.Amount(value, "value"),
         DueDate = Require.Date(dueDate, "dueDate"),
         AccountID = accountId
      };
      entry.Reposition();
      return entry;
   }

   /// <summary>A transfer leg is born paid: the money leaves one account and reaches the other on the same day.</summary>
   public static Entry TransferLeg(string resourceId, EntryType type, string transferId, string text, decimal value, DateTime date, long accountId)
   {
      var entry = Create(resourceId, type, text.Length > TextMaxLength ? text[..TextMaxLength] : text, value, date, accountId);
      entry.TransferID = transferId;
      entry.Paid = true;
      entry.PayDate = entry.DueDate;
      entry.Reposition();
      return entry;
   }

   /// <summary>Rebuilds an entry exactly as it was recorded elsewhere (data import).</summary>
   public static Entry Restore(
      string resourceId, EntryType type, string text, decimal value, DateTime dueDate, bool paid, long accountId,
      long? categoryId, long? patternId, long? recurrencyId, short? recurrencyItem, short? recurrencyTotal, string? transferId)
   {
      var entry = Create(resourceId, type, text, value, dueDate, accountId);
      entry.CategoryID = categoryId;
      entry.PatternID = patternId;
      entry.RecurrencyID = recurrencyId;
      entry.RecurrencyItem = recurrencyItem;
      entry.RecurrencyTotal = recurrencyTotal;
      entry.TransferID = string.IsNullOrEmpty(transferId) ? null : transferId;
      entry.Paid = paid;
      entry.PayDate = paid ? entry.DueDate : null;
      entry.Reposition();
      return entry;
   }

   /// <summary>What defines the entry, without the columns derived from it.</summary>
   public EntryState Snapshot() =>
      new(Type, AccountID, Text, CategoryID, RecurrencyID, IsTransfer ? TransferID : null, DueDate, EntryValue, Paid, PayDate);

   /// <summary>Brings back an entry that was removed, exactly as it was.</summary>
   public static Entry FromState(string resourceId, EntryState state, long? patternId, long? recurrencyId)
   {
      var entry = new Entry { ResourceID = resourceId };
      entry.RevertTo(state, patternId, recurrencyId);
      return entry;
   }

   /// <summary>Returns the entry to a previous state. Pattern and series are passed in because their ids may have changed since.</summary>
   public void RevertTo(EntryState state, long? patternId, long? recurrencyId)
   {
      Type = state.Type;
      AccountID = state.AccountId;
      Text = state.Text;
      CategoryID = state.CategoryId;
      PatternID = state.CategoryId is null ? null : patternId;
      TransferID = string.IsNullOrEmpty(state.TransferId) ? null : state.TransferId;
      DueDate = state.DueDate;
      EntryValue = state.Value;
      Paid = state.Paid;
      PayDate = state.Paid ? state.PayDate ?? state.DueDate : null;
      if (RecurrencyID != recurrencyId)
      {
         RecurrencyID = recurrencyId;
         RecurrencyItem = null;
         RecurrencyTotal = null;
      }
      Reposition();
   }

   /// <summary>Sets what the entry is about. The pattern is the remembered description/category pair, if any.</summary>
   public void Describe(string text, Category? category, long? patternId)
   {
      if (IsTransfer) throw new DomainException("Transferências não têm categoria nem descrição livre.");
      if (category is not null && category.Type != Type)
         throw new DomainException("A categoria escolhida é de outro tipo (receita/despesa).") { Field = "categoryId" };
      Text = Require.Text(text, "text", TextMaxLength);
      CategoryID = category?.CategoryID;
      PatternID = category is null ? null : patternId;
   }

   /// <summary>Text of a transfer leg, which names the account on the other side.</summary>
   public void RenameLeg(string text) => Text = text.Length > TextMaxLength ? text[..TextMaxLength] : text;

   public void ChangeValue(decimal value) => EntryValue = Require.Amount(value, "value");

   public void MoveToAccount(long accountId) => AccountID = accountId;

   public void Reschedule(DateTime dueDate)
   {
      DueDate = Require.Date(dueDate, "dueDate");
      if (IsTransfer) PayDate = DueDate;
      Reposition();
   }

   public void Pay(DateTime payDate)
   {
      Paid = true;
      PayDate = Require.Date(payDate, "payDate");
      Reposition();
   }

   public void Unpay()
   {
      if (IsTransfer) throw new DomainException("Transferências são sempre efetivadas.");
      Paid = false;
      PayDate = null;
      Reposition();
   }

   public void JoinSeries(long recurrencyId) => RecurrencyID = recurrencyId;

   public void NumberInSeries(int item, int total)
   {
      RecurrencyItem = (short)Math.Min(item, short.MaxValue);
      RecurrencyTotal = (short)Math.Min(total, short.MaxValue);
   }

   /// <summary>Gives the entry its ordering key. Needed once after insertion, when the id becomes known.</summary>
   public void PlaceInOrder()
   {
      if (EntryID > 0) Sorting = LedgerRules.Sorting(SearchDate, EntryID);
   }

   private void Reposition()
   {
      SearchDate = LedgerRules.SearchDate(DueDate, Paid, PayDate);
      PlaceInOrder();
   }
}

/// <summary>
/// Memento of an <see cref="Entry"/>: enough to tell whether it changed and to put it back.
/// Derived columns (ordering key, effective date, numbering in the series, pattern) are left out.
/// </summary>
public sealed record EntryState(
   short Type, long? AccountId, string Text, long? CategoryId, long? RecurrencyId, string? TransferId,
   DateTime DueDate, decimal Value, bool Paid, DateTime? PayDate)
{
   /// <summary>Same entry from the user's point of view. Series ids are ignored: a restored series gets a new one.</summary>
   public bool Matches(EntryState other) => this with { RecurrencyId = null } == other with { RecurrencyId = null };
}
