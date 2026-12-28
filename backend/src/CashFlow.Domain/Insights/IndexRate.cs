namespace CashFlow.Domain.Insights;

/// <summary>What a public economic index says about money. Each currency has its own index of each kind.</summary>
public enum IndexKind
{
   /// <summary>How much prices rose: what turns an amount of some years ago into the money of today.</summary>
   Prices,

   /// <summary>What money earns without risk: the yardstick an investment is measured against.</summary>
   Reference
}

/// <summary>
/// Monthly variation of a public economic index (inflation, a reference interest rate), in percent.
/// Reference data shared by every workspace; it never holds anything about a user.
/// </summary>
public class IndexRate
{
   public const int CodeMaxLength = 10;

   private IndexRate() { }

   /// <summary>The short name the index goes by where it is published: IPCA, CPI-U.</summary>
   public string IndexCode { get; private set; } = default!;
   public short Year { get; private set; }
   public short Month { get; private set; }

   /// <summary>Variation in the month, in percent: 0.56 means 0.56%.</summary>
   public decimal Rate { get; private set; }

   public static IndexRate Of(string indexCode, int year, int month, decimal rate) =>
      new() { IndexCode = indexCode, Year = (short)year, Month = (short)month, Rate = rate };

   public void Change(decimal rate) => Rate = rate;
}
