using CashFlow.Domain.Common;

namespace CashFlow.Domain.Statements;

/// <summary>
/// How the workspace calls something that a bank or card statement describes in its own words:
/// "PAG*PADARIAPAOQUENTE 0123" is "Padaria", under Alimentação. Learned when a statement is applied.
/// </summary>
public class StatementAlias : ITenantOwned
{
   public const int KeyMaxLength = 200;

   private StatementAlias() { }

   public long StatementAliasID { get; private set; }
   public string ResourceID { get; private set; } = default!;

   /// <summary>The statement description, normalised (upper case, no accents, no numbers).</summary>
   public string Key { get; private set; } = default!;
   public short Type { get; private set; }
   public string Text { get; private set; } = default!;
   public long? CategoryID { get; private set; }
   public int Uses { get; private set; }
   public DateTime UpdatedAt { get; private set; }

   public static StatementAlias Learn(string resourceId, string key, EntryType type, string text, long? categoryId)
   {
      var alias = new StatementAlias { ResourceID = resourceId, Key = key.Length > KeyMaxLength ? key[..KeyMaxLength] : key, Type = (short)type };
      alias.Confirm(text, categoryId);
      return alias;
   }

   /// <summary>The last answer wins: a correction replaces what was learned before.</summary>
   public void Confirm(string text, long? categoryId)
   {
      Text = text;
      CategoryID = categoryId;
      Uses++;
      UpdatedAt = DateTime.UtcNow;
   }
}
