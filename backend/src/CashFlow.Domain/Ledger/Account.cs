using CashFlow.Domain.Common;

namespace CashFlow.Domain.Ledger;

/// <summary>Where money sits: wallet, bank account, credit card, investment or voucher.</summary>
public class Account : LegacyEntity, ITenantOwned
{
   public const int TextMaxLength = 100;

   private Account() { }

   public long AccountID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public string Text { get; private set; } = default!;
   public short Type { get; private set; }
   public short? ClosingDay { get; private set; }
   public short? DueDay { get; private set; }
   public bool Active { get; private set; }

   public AccountType Kind => (AccountType)Type;

   public static Account Open(string resourceId, string text, AccountType type, bool active = true, short? closingDay = null, short? dueDay = null)
   {
      var account = new Account { ResourceID = resourceId };
      account.Change(text, type, active, closingDay, dueDay);
      return account;
   }

   public void Change(string text, AccountType type, bool active, short? closingDay, short? dueDay)
   {
      if (!Enum.IsDefined(type)) throw new DomainException("Tipo de conta inválido.") { Field = "type" };
      Text = Require.Text(text, "text", TextMaxLength);
      Type = (short)type;
      Active = active;

      // Only credit cards have an invoice cycle.
      if (type == AccountType.CreditCard)
      {
         if (dueDay is null) throw new DomainException("Informe o dia de vencimento da fatura.") { Field = "dueDay" };
         DueDay = Require.DayOfMonth(dueDay, "dueDay");
         ClosingDay = Require.DayOfMonth(closingDay, "closingDay");
      }
      else
      {
         DueDay = null;
         ClosingDay = null;
      }
   }
}
