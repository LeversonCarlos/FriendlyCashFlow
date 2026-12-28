using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CashFlow.Application.Common;

namespace CashFlow.UnitTests.Application;

public partial class TranslationsTests
{
   [Fact]
   public void Messages_follow_the_language_of_the_reader()
   {
      Assert.Equal("Preencha este campo.", In("pt-BR", () => Loc.T("Preencha este campo.")));
      Assert.Equal("This field is required.", In("en-US", () => Loc.T("Preencha este campo.")));
   }

   [Fact]
   public void Arguments_are_formatted_for_the_language_of_the_reader()
   {
      Assert.Equal("1.234,50", In("pt-BR", () => Loc.Money(1234.5m)));
      Assert.Equal("1,234.50", In("en-US", () => Loc.Money(1234.5m)));
   }

   [Fact]
   public void A_new_workspace_starts_in_the_currency_of_the_readers_language()
   {
      Assert.Equal("BRL", In("pt-BR", () => Loc.Currency));
      Assert.Equal("USD", In("en-US", () => Loc.Currency));
      Assert.Equal("BRL", In("pt-PT", () => Loc.Currency));
      Assert.Equal("USD", In("en-GB", () => Loc.Currency));
      // A language the application does not speak reads Portuguese, and starts in its currency.
      Assert.Equal("BRL", In("fr-FR", () => Loc.Currency));
   }

   [Fact]
   public void A_sentence_without_translation_falls_back_to_portuguese() =>
      Assert.Equal("Frase ainda não traduzida.", In("en-US", () => Loc.T("Frase ainda não traduzida.")));

   [Fact]
   public void Every_translation_keeps_the_placeholders_of_its_source()
   {
      foreach (var (source, translated) in Translations.EnUs)
         Assert.Equal(Placeholders().Matches(source).Select(x => x.Value).Order(), Placeholders().Matches(translated).Select(x => x.Value).Order());
   }

   /// <summary>Reads the source code so that a new message cannot be added without its en-US translation.</summary>
   [Fact]
   public void Every_message_written_in_the_code_has_an_english_translation()
   {
      var sources = Path.Combine(RepositoryRoot(), "src");
      var missing = Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
         .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.EndsWith("Translations.cs") && !file.Contains("Migrations"))
         .SelectMany(file => Messages().Matches(File.ReadAllText(file)).Select(match => Regex.Unescape(match.Groups["text"].Value)))
         .Where(LooksLikeASentence)
         .Distinct()
         .Where(message => !Translations.EnUs.ContainsKey(message))
         .ToList();

      Assert.True(missing.Count == 0, "Missing en-US translation for:\n" + string.Join("\n", missing));
   }

   // Calls that carry a user-facing message as their (first or second) string argument.
   [GeneratedRegex(@"(?:Loc\.T\(|DomainException\(|Errors\.\w+\((?:[\w+ ]*""[\w.\[\]]*""\s*,\s*)?|errors\.Add\([\w+ ]*""[\w.\[\]]*""\s*,\s*|return )""(?<text>(?:[^""\\]|\\.)+)""")]
   private static partial Regex Messages();

   [GeneratedRegex(@"\{\d+\}")]
   private static partial Regex Placeholders();

   private static bool LooksLikeASentence(string text) => text.Contains(' ') && text.Any(c => c > 127 || char.IsUpper(c)) && !text.Contains("  ") && !text.StartsWith("Attempt");

   private static string In(string culture, Func<string> action)
   {
      var previous = CultureInfo.CurrentUICulture;
      CultureInfo.CurrentUICulture = new CultureInfo(culture);
      try
      {
         return action();
      }
      finally
      {
         CultureInfo.CurrentUICulture = previous;
      }
   }

   private static string RepositoryRoot([CallerFilePath] string thisFile = "") =>
      Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));
}
