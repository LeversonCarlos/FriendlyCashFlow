namespace CashFlow.Domain.Insights;

/// <summary>
/// Monthly variation of a public economic index (inflation, interbank rate), in percent.
/// Reference data shared by every workspace; it never holds anything about a user.
/// </summary>
public class IndexRate
{
   /// <summary>Consumer price index of Brazil (IBGE), the official inflation.</summary>
   public const string Ipca = "IPCA";

   /// <summary>Interbank deposit rate of Brazil, the usual yardstick for fixed-income investments.</summary>
   public const string Cdi = "CDI";

   private IndexRate() { }

   public string IndexCode { get; private set; } = default!;
   public short Year { get; private set; }
   public short Month { get; private set; }

   /// <summary>Variation in the month, in percent: 0.56 means 0.56%.</summary>
   public decimal Rate { get; private set; }

   public static IndexRate Of(string indexCode, int year, int month, decimal rate) =>
      new() { IndexCode = indexCode, Year = (short)year, Month = (short)month, Rate = rate };

   public void Change(decimal rate) => Rate = rate;
}
