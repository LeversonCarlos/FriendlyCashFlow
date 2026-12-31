using System.Globalization;

namespace CashFlow.Application.Common;

public static class Loc
{
   public static readonly string[] SupportedCultures = ["pt-BR", "en-US"];

   public static string T(string source, params object?[] args)
   {
      var culture = CultureInfo.CurrentUICulture;
      var template = culture.TwoLetterISOLanguageName == "en" && Translations.EnUs.TryGetValue(source, out var translated)
         ? translated
         : source;
      return args.Length == 0 ? template : string.Format(culture, template, args);
   }

   public static string Money(decimal value) => value.ToString("N2", CultureInfo.CurrentUICulture);

   public static string Currency
   {
      get
      {
         var culture = CultureInfo.CurrentUICulture;
         var name = SupportedCultures.FirstOrDefault(x => x == culture.Name)
            ?? SupportedCultures.FirstOrDefault(x => x.StartsWith(culture.TwoLetterISOLanguageName, StringComparison.Ordinal))
            ?? SupportedCultures[0];
         return new RegionInfo(name).ISOCurrencySymbol;
      }
   }

   public static string Date(DateTime value) => value.ToString("d", CultureInfo.CurrentUICulture);

   public static string Percent(decimal ratio) => ratio.ToString("P0", CultureInfo.CurrentUICulture);
}
