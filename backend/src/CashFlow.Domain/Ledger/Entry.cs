using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

public class Entry : LegacyEntity, ITenantOwned
{
   public const int TextMaxLength = 500;

   private Entry() { }

   public long EntryID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public short Type { get; private set; }
   public long? AccountID { get; private set; }

   /// <summary>Pay date when paid, due date otherwise.</summary>
   public DateTime SearchDate { get; private set; }
   public string Text { get; private set; } = default!;
   public long? CategoryID { get; private set; }
   public long? PatternID { get; private set; }
   public long? RecurrencyID { get; private set; }
   public short? RecurrencyItem { get; private set; }
   public short? RecurrencyTotal { get; private set; }

   public string? TransferID { get; private set; }
   public DateTime DueDate { get; private set; }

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

   public static Entry TransferLeg(string resourceId, EntryType type, string transferId, string text, decimal value, DateTime date, long accountId)
   {
      var entry = Create(resourceId, type, text.Length > TextMaxLength ? text[..TextMaxLength] : text, value, date, accountId);
      entry.TransferID = transferId;
      entry.Paid = true;
      entry.PayDate = entry.DueDate;
      entry.Reposition();
      return entry;
   }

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

   public EntryState Snapshot() =>
      new(Type, AccountID, Text, CategoryID, RecurrencyID, IsTransfer ? TransferID : null, DueDate, EntryValue, Paid, PayDate);

   public static Entry FromState(string resourceId, EntryState state, long? patternId, long? recurrencyId)
   {
      var entry = new Entry { ResourceID = resourceId };
      entry.RevertTo(state, patternId, recurrencyId);
      return entry;
   }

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

   public void Describe(string text, Category? category, long? patternId)
   {
      if (IsTransfer) throw new DomainException("Transferências não têm categoria nem descrição livre.");
      if (category is not null && category.Type != Type)
         throw new DomainException("A categoria escolhida é de outro tipo (receita/despesa).") { Field = "categoryId" };
      Text = Require.Text(text, "text", TextMaxLength);
      CategoryID = category?.CategoryID;
      PatternID = category is null ? null : patternId;
   }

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

public sealed record EntryState(
   short Type, long? AccountId, string Text, long? CategoryId, long? RecurrencyId, string? TransferId,
   DateTime DueDate, decimal Value, bool Paid, DateTime? PayDate)
{
   /// <summary>Series ids are ignored because a restored series gets a new one.</summary>
   public bool Matches(EntryState other) => this with { RecurrencyId = null } == other with { RecurrencyId = null };
}
