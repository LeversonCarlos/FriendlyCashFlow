using System.Globalization;

namespace CashFlow.Application.Common;

/// <summary>
/// Message localisation in the gettext style: the pt-BR sentence is the key and the other
/// languages are looked up in a catalog. The language comes from the request
/// (<c>Accept-Language</c>), which ASP.NET exposes as <see cref="CultureInfo.CurrentUICulture"/>.
/// A sentence without translation falls back to pt-BR, so a missing entry never breaks a response.
/// </summary>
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

   /// <summary>
   /// An amount with the separators of the reader's language and no currency symbol: these sentences are
   /// kept (the audit trail) and read in workspaces of any currency.
   /// </summary>
   public static string Money(decimal value) => value.ToString("N2", CultureInfo.CurrentUICulture);

   /// <summary>The currency of the country whose language the person is reading: what a new workspace starts in.</summary>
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

   /// <summary>A calendar date the short way of the reader's language: 28/12/2026 in Portuguese.</summary>
   public static string Date(DateTime value) => value.ToString("d", CultureInfo.CurrentUICulture);

   public static string Percent(decimal ratio) => ratio.ToString("P0", CultureInfo.CurrentUICulture);
}
