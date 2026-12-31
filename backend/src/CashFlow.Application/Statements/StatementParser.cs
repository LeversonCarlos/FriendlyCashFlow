using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CashFlow.Application.Statements;

/// <param name="Number">Which installment this is.</param>
/// <param name="Total">How many installments the purchase has.</param>
public sealed record StatementInstallment(int Number, int Total);

/// <summary>One movement of a bank or card statement.</summary>
/// <param name="Description">As the statement words it, without the installment marker.</param>
/// <param name="Amount">Positive for a charge or purchase, negative for a credit (refund or payment).</param>
/// <param name="Kind"><c>purchase</c>, <c>refund</c> or <c>payment</c>.</param>
/// <param name="Card">The last four digits of the card the movement was made with, when the statement prints them.</param>
public sealed record StatementLine(DateOnly Date, string Description, decimal Amount, string Kind, StatementInstallment? Installment = null, string? Card = null)
{
   public const string Purchase = "purchase";
   public const string Refund = "refund";
   public const string Payment = "payment";
}

/// <param name="Format"><c>csv</c>, <c>ofx</c>, <c>text</c> or <c>pdf</c>.</param>
/// <param name="Total">Sum of the amounts, payments excluded.</param>
/// <param name="Skipped">Lines that did not look like a movement.</param>
/// <param name="DueDate">The due date the invoice prints, when it does.</param>
public sealed record ParsedStatement(
   string Format, IReadOnlyList<StatementLine> Lines, decimal Total, int Skipped, IReadOnlyList<string> Warnings, DateOnly? DueDate = null);

/// <summary>
/// Reads the movements out of a statement: an OFX file, a CSV export, or the text copied from a PDF.
/// Understands the Brazilian conventions: <c>dd/mm</c> without the year, <c>1.234,56</c>, "PARCELA 03/10".
/// Pure: nothing here touches the database.
/// </summary>
public static partial class StatementParser
{
   public const int MaxLines = 5000;

   /// <param name="reference">A date inside the statement period (the invoice month); gives the year to dates written without one.</param>
   public static ParsedStatement Parse(string content, DateOnly reference, string? format = null)
   {
      content = (content ?? string.Empty).TrimStart('\uFEFF');
      var lines = new List<StatementLine>();
      var warnings = new List<string>();
      int skipped;
      // The day the invoice says it is due knows the year of a purchase better than the month it was sent for.
      var dueDate = PrintedDueDate(content);
      reference = dueDate ?? reference;

      if (OfxTransaction().IsMatch(content))
      {
         format ??= "ofx";
         skipped = ReadOfx(content, reference, lines);
      }
      else if (DelimiterOf(content) is { } delimiter)
      {
         format ??= "csv";
         skipped = ReadCsv(content, delimiter, reference, lines);
      }
      else
      {
         format ??= "text";
         skipped = ReadText(content, reference, lines);
      }

      return Result(format, lines, skipped, warnings, dueDate);
   }

   /// <summary>The lines as a statement: capped, and totalled without the payments.</summary>
   internal static ParsedStatement Result(string format, List<StatementLine> lines, int skipped, List<string> warnings, DateOnly? dueDate = null)
   {
      if (lines.Count > MaxLines)
      {
         warnings.Add(Common.Loc.T("O extrato tem mais de {0} linhas; as demais foram ignoradas.", MaxLines));
         lines.RemoveRange(MaxLines, lines.Count - MaxLines);
      }
      return new ParsedStatement(format, lines, lines.Where(x => x.Kind != StatementLine.Payment).Sum(x => x.Amount), skipped, warnings, dueDate);
   }

   /// <summary>
   /// A line read by something other than these rules, brought to their shape: a kind that exists (by the
   /// sign when it does not), a purchase positive, a refund or a payment negative.
   /// </summary>
   internal static StatementLine Shaped(StatementLine line)
   {
      var kind = line.Kind is StatementLine.Purchase or StatementLine.Refund or StatementLine.Payment ? line.Kind
         : line.Amount < 0 ? StatementLine.Refund
         : StatementLine.Purchase;
      var amount = Math.Abs(line.Amount);
      return line with { Kind = kind, Amount = kind == StatementLine.Purchase ? amount : -amount, Description = Spaces().Replace(line.Description, " ").Trim() };
   }

   // ---- OFX -----------------------------------------------------------------------------------

   private static int ReadOfx(string content, DateOnly reference, List<StatementLine> lines)
   {
      var skipped = 0;
      foreach (Match transaction in OfxTransaction().Matches(content))
      {
         var body = transaction.Groups["body"].Value;
         var posted = OfxTag(body, "DTPOSTED");
         var description = OfxTag(body, "MEMO") is { Length: > 0 } memo ? memo : OfxTag(body, "NAME");
         if (posted.Length < 8 || !DateOnly.TryParseExact(posted[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
             || !TryAmount(OfxTag(body, "TRNAMT"), out var amount) || amount == 0)
         {
            skipped++;
            continue;
         }
         // OFX signs from the account's point of view: money out is negative.
         lines.Add(Line(date, description, -amount, null));
      }
      return skipped;
   }

   private static string OfxTag(string body, string tag)
   {
      var match = Regex.Match(body, $@"<{tag}>\s*([^<\r\n]*)", RegexOptions.IgnoreCase);
      return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : string.Empty;
   }

   // ---- CSV -----------------------------------------------------------------------------------

   /// <summary>The delimiter that splits most of the first lines into the same number (three or more) of fields; null when it is not a table.</summary>
   private static char? DelimiterOf(string content)
   {
      var sample = NonEmptyLines(content).Take(12).ToList();
      if (sample.Count < 2) return null;
      foreach (var delimiter in new[] { ';', '\t', ',' })
      {
         var counts = sample.Select(x => Split(x, delimiter).Length).ToList();
         var common = counts.GroupBy(x => x).OrderByDescending(g => g.Count()).First();
         if (common.Key >= 3 && common.Count() >= Math.Max(2, sample.Count * 0.6)) return delimiter;
      }
      return null;
   }

   private static int ReadCsv(string content, char delimiter, DateOnly reference, List<StatementLine> lines)
   {
      var rows = NonEmptyLines(content).Select(x => Split(x, delimiter)).ToList();
      // The header is the first line that names a date and a value column; without one, columns are told apart by what they hold.
      int header = -1, dateColumn = -1, textColumn = -1, amountColumn = -1, installmentColumn = -1;
      for (var i = 0; i < Math.Min(rows.Count - 1, 10) && header < 0; i++)
      {
         if (rows[i].Any(cell => TryDate(cell, reference, out _))) continue;
         var names = rows[i].Select(x => StatementText.Normalize(x)).ToList();
         var date = names.FindIndex(x => x.Contains("DATA") || x.Contains("DATE"));
         var amount = names.FindLastIndex(x => (x.Contains("VALOR") || x.Contains("AMOUNT") || x.Contains("VALUE") || x.Contains("QUANTIA")) && !x.Contains("US") && !x.Contains("DOLAR"));
         if (date < 0 || amount < 0) continue;
         (header, dateColumn, amountColumn) = (i, date, amount);
         textColumn = names.FindIndex(x => DescriptionHeaders.Any(x.Contains));
         installmentColumn = names.FindIndex(x => x.Contains("PARCELA"));
      }

      var skipped = 0;
      var start = lines.Count;
      foreach (var row in rows.Skip(header + 1))
      {
         var d = dateColumn >= 0 ? dateColumn : Array.FindIndex(row, cell => TryDate(cell, reference, out _));
         var a = amountColumn >= 0 ? amountColumn : Array.FindLastIndex(row, cell => !TryDate(cell, reference, out _) && TryAmount(cell, out _));
         var t = textColumn >= 0 ? textColumn : LongestText(row, d, a);
         if (d < 0 || a < 0 || t < 0 || d >= row.Length || a >= row.Length || t >= row.Length
             || !TryDate(row[d], reference, out var date) || !TryAmount(row[a], out var amount) || amount == 0 || string.IsNullOrWhiteSpace(row[t]))
         {
            skipped++;
            continue;
         }
         var installment = installmentColumn >= 0 && installmentColumn < row.Length ? InstallmentOf(row[installmentColumn]) : null;
         lines.Add(Line(date, row[t], amount, installment));
      }

      ChargesPositive(lines, start);
      return skipped;
   }

   /// <summary>
   /// Card statements list purchases as positive numbers; bank exports list money out as negative, and
   /// some invoices write a dash before every purchase and a plus before what was paid. Either way,
   /// a charge ends up positive: the sign most lines have is the sign of a charge.
   /// </summary>
   private static void ChargesPositive(List<StatementLine> lines, int start)
   {
      var read = lines.Skip(start).ToList();
      if (read.Count(x => x.Amount < 0) <= read.Count(x => x.Amount > 0)) return;
      for (var i = start; i < lines.Count; i++) lines[i] = Line(lines[i].Date, lines[i].Description, -lines[i].Amount, lines[i].Installment) with { Card = lines[i].Card };
   }

   private static readonly string[] DescriptionHeaders =
      ["DESCRI", "TITLE", "TITULO", "ESTABELECIMENTO", "LANCAMENTO", "HISTORICO", "MEMO", "NOME", "DETALHE"];

   private static int LongestText(string[] row, int dateColumn, int amountColumn)
   {
      var best = -1;
      for (var i = 0; i < row.Length; i++)
      {
         if (i == dateColumn || i == amountColumn || !row[i].Any(char.IsLetter)) continue;
         if (best < 0 || row[i].Length > row[best].Length) best = i;
      }
      return best;
   }

   private static string[] Split(string line, char delimiter)
   {
      var fields = new List<string>();
      var field = new StringBuilder();
      var quoted = false;
      for (var i = 0; i < line.Length; i++)
      {
         var c = line[i];
         if (quoted)
         {
            if (c != '"') field.Append(c);
            else if (i + 1 < line.Length && line[i + 1] == '"')
            {
               field.Append('"');
               i++;
            }
            else quoted = false;
         }
         else if (c == '"' && field.Length == 0) quoted = true;
         else if (c == delimiter)
         {
            fields.Add(field.ToString().Trim());
            field.Clear();
         }
         else field.Append(c);
      }
      fields.Add(field.ToString().Trim());
      return [.. fields];
   }

   // ---- text copied from a PDF ----------------------------------------------------------------

   private static int ReadText(string content, DateOnly reference, List<StatementLine> lines)
   {
      var skipped = 0;
      var start = lines.Count;
      string? card = null;
      foreach (var raw in NonEmptyLines(content))
      {
         // Some invoices name the card once, above the purchases made with it.
         if (CardHeading().Match(raw) is { Success: true } heading) card = heading.Groups["card"].Value;
         var match = TextLine().Match(raw.Replace(TypographicMinus, '-'));
         if (!match.Success || !TryDate(match.Groups["date"].Value, reference, out var date) || !TryAmount(match.Groups["amount"].Value + match.Groups["suffix"].Value, out var amount) || amount == 0)
         {
            skipped++;
            continue;
         }
         // A column left empty comes as a dash of its own between the description and the amount.
         var description = match.Groups["text"].Value.Trim();
         if (description.EndsWith(" -", StringComparison.Ordinal)) description = description[..^2].TrimEnd();
         if (description.Length == 0 || Summaries().IsMatch(StatementText.Normalize(description)))
         {
            skipped++;
            continue;
         }
         var line = Line(date, description, amount, null);
         lines.Add(line.Card is null && card is not null ? line with { Card = card } : line);
      }
      ChargesPositive(lines, start);
      return skipped;
   }

   /// <summary>The due date an invoice prints, with its year: the one it repeats the most.</summary>
   internal static DateOnly? PrintedDueDate(string content) =>
      DueDate().Matches(content)
         .Select(x => TryDate(Spaces().Replace(x.Groups["date"].Value, " "), default, out var date) ? date : (DateOnly?)null)
         .OfType<DateOnly>().GroupBy(x => x).OrderByDescending(x => x.Count()).Select(x => (DateOnly?)x.Key).FirstOrDefault();

   // ---- pieces --------------------------------------------------------------------------------

   private static StatementLine Line(DateOnly date, string description, decimal amount, StatementInstallment? installment)
   {
      var card = MaskedCard().Match(description);
      description = Spaces().Replace(card.Success ? description[card.Length..] : description, " ").Trim();
      if (installment is null) (description, installment) = SplitInstallment(description);
      var kind = PaymentWords().IsMatch(StatementText.Normalize(description)) ? StatementLine.Payment
         : amount < 0 ? StatementLine.Refund
         : StatementLine.Purchase;
      return new StatementLine(date, description, amount, kind, installment, card.Success ? card.Groups["card"].Value : null);
   }

   /// <summary>Takes "PARCELA 03/10", "(3/10)", "3 de 10" or a trailing "03/10" out of the description.</summary>
   internal static (string Description, StatementInstallment? Installment) SplitInstallment(string description)
   {
      foreach (var pattern in new[] { InstallmentWord(), InstallmentParenthesis(), InstallmentTrailing() })
      {
         var match = pattern.Match(description);
         if (!match.Success || InstallmentOf(match.Groups["n"].Value + "/" + match.Groups["t"].Value) is not { } installment) continue;
         var rest = (description[..match.Index] + " " + description[(match.Index + match.Length)..]).Trim().TrimEnd('-', '–', '*', ',').Trim();
         return (Spaces().Replace(rest, " "), installment);
      }
      return (description, null);
   }

   private static StatementInstallment? InstallmentOf(string text)
   {
      var match = Fraction().Match(text);
      if (!match.Success) return null;
      var number = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
      var total = int.Parse(match.Groups["t"].Value, CultureInfo.InvariantCulture);
      return number >= 1 && total >= 2 && number <= total ? new StatementInstallment(number, total) : null;
   }

   /// <summary>Reads <c>1.234,56</c>, <c>1,234.56</c>, <c>-12,50</c>, <c>12,50-</c>, <c>R$ 12,50</c>, <c>(12,50)</c> and <c>12.5</c>.</summary>
   internal static bool TryAmount(string text, out decimal amount)
   {
      amount = 0;
      var value = (text ?? string.Empty).Replace(TypographicMinus, '-').Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(" ", string.Empty).Replace("\u00A0", string.Empty).Trim();
      if (value.Length == 0) return false;

      var negative = false;
      if (value.StartsWith('(') && value.EndsWith(')')) (negative, value) = (true, value[1..^1]);
      if (value.EndsWith("CR", StringComparison.OrdinalIgnoreCase)) (negative, value) = (true, value[..^2]);
      else if (value.EndsWith('C') || value.EndsWith('c')) (negative, value) = (true, value[..^1]);
      else if (value.EndsWith('D') || value.EndsWith('d')) value = value[..^1];
      if (value.EndsWith('-')) (negative, value) = (!negative, value[..^1]);
      if (value.StartsWith('-')) (negative, value) = (!negative, value[1..]);
      else if (value.StartsWith('+')) value = value[1..];
      if (!Digits().IsMatch(value)) return false;

      var comma = value.LastIndexOf(',');
      var dot = value.LastIndexOf('.');
      var separator = Math.Max(comma, dot);
      if (separator >= 0)
      {
         var decimals = value.Length - separator - 1;
         var isDecimal = (comma >= 0 && dot >= 0) || decimals is 1 or 2 || (separator == comma && decimals != 3);
         value = isDecimal
            ? value[..separator].Replace(".", string.Empty).Replace(",", string.Empty) + "." + value[(separator + 1)..]
            : value.Replace(".", string.Empty).Replace(",", string.Empty);
      }
      if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount) || amount > 999_999_999m) return false;
      amount = Math.Round(negative ? -amount : amount, 2);
      return true;
   }

   /// <summary>Reads <c>dd/mm/yyyy</c>, <c>dd/mm/yy</c>, <c>dd/mm</c>, <c>yyyy-mm-dd</c>, <c>12 MAR</c> and <c>12 de março de 2026</c>.</summary>
   internal static bool TryDate(string text, DateOnly reference, out DateOnly date)
   {
      date = default;
      var value = (text ?? string.Empty).Trim();
      if (value.Length is < 3 or > 30) return false;

      var iso = IsoDate().Match(value);
      if (iso.Success) return Build(Number(iso, "y"), Number(iso, "m"), Number(iso, "d"), out date);

      var numeric = NumericDate().Match(value);
      if (numeric.Success)
      {
         var day = Number(numeric, "d");
         var month = Number(numeric, "m");
         if (!numeric.Groups["y"].Success) return WithoutYear(day, month, reference, out date);
         var year = Number(numeric, "y");
         return Build(year < 100 ? 2000 + year : year, month, day, out date);
      }

      var named = NamedDate().Match(value);
      if (named.Success && MonthNames.TryGetValue(StatementText.Normalize(named.Groups["m"].Value) is { Length: >= 3 } name ? name[..3] : string.Empty, out var monthNumber))
      {
         var day = Number(named, "d");
         return named.Groups["y"].Success ? Build(Number(named, "y"), monthNumber, day, out date) : WithoutYear(day, monthNumber, reference, out date);
      }
      return false;
   }

   /// <summary>A date without year belongs to the statement period: the latest one that is not after it. An installment bought in November shows up on the February invoice.</summary>
   private static bool WithoutYear(int day, int month, DateOnly reference, out DateOnly date)
   {
      if (!Build(reference.Year, month, day, out date) && !Build(reference.Year - 1, month, day, out date)) return false;
      if (date > reference.AddDays(31)) Build(reference.Year - 1, month, day, out date);
      return true;
   }

   private static bool Build(int year, int month, int day, out DateOnly date)
   {
      date = default;
      if (year is < 1990 or > 2200 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
      date = new DateOnly(year, month, day);
      return true;
   }

   private static int Number(Match match, string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

   /// <summary>The minus sign some banks print in place of the hyphen of the keyboard.</summary>
   private const char TypographicMinus = '\u2212';

   private static IEnumerable<string> NonEmptyLines(string content) =>
      content.Split('\n').Select(x => x.Trim('\r', ' ', '\t')).Where(x => x.Length > 0);

   private static readonly Dictionary<string, int> MonthNames = new()
   {
      ["JAN"] = 1, ["FEV"] = 2, ["FEB"] = 2, ["MAR"] = 3, ["ABR"] = 4, ["APR"] = 4, ["MAI"] = 5, ["MAY"] = 5, ["JUN"] = 6,
      ["JUL"] = 7, ["AGO"] = 8, ["AUG"] = 8, ["SET"] = 9, ["SEP"] = 9, ["OUT"] = 10, ["OCT"] = 10, ["NOV"] = 11, ["DEZ"] = 12, ["DEC"] = 12
   };

   [GeneratedRegex(@"<STMTTRN>(?<body>.*?)(?:</STMTTRN>|(?=<STMTTRN>)|\z)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
   private static partial Regex OfxTransaction();

   [GeneratedRegex(@"^\s*(?<date>\d{1,2}[/.\-]\d{1,2}(?:[/.\-]\d{2,4})?|\d{4}-\d{2}-\d{2}|\d{1,2}\s+(?:de\s+)?[A-Za-zçÇ]{3,9}\.?(?:\s+(?:de\s+)?\d{4})?)\s+(?<text>.*?)\s+(?<amount>[-+]?\s?(?:R\$\s?)?[-+]?\d+(?:\.\d{3})*,\d{2}|[-+]?\d+\.\d{2})\s?(?<suffix>-|CR|C|D)?\s*$", RegexOptions.IgnoreCase)]
   private static partial Regex TextLine();

   [GeneratedRegex(@"\bvenc(?:imento|to)\b[^\d]{0,40}(?<date>\d{1,2}[/.\-]\d{1,2}[/.\-]\d{4}|\d{1,2}\s+(?:de\s+)?[A-Za-zçÇ]{3,9}\.?\s+(?:de\s+)?\d{4})", RegexOptions.IgnoreCase)]
   private static partial Regex DueDate();

   [GeneratedRegex(@"^(TOTAL|SUBTOTAL|SALDO|LIMITE|VALOR TOTAL|PAGAMENTO MINIMO|ENCARGOS PREVISTOS)\b")]
   private static partial Regex Summaries();

   [GeneratedRegex(@"\b(PAGAMENTO|PAGTO|PGTO)\b.*\b(FATURA|EFETUADO|RECEBIDO|DEBITO AUTOMATICO|DEB AUT|BOLETO)\b|^(PAGAMENTO|PAGTO|PGTO)S?( EM .*)?$|\bPAGAMENTO ON ?LINE\b")]
   private static partial Regex PaymentWords();

   [GeneratedRegex(@"\bPARC(?:ELA)?\.?\s*(?<n>\d{1,2})\s*(?:/|DE)\s*(?<t>\d{1,2})\b", RegexOptions.IgnoreCase)]
   private static partial Regex InstallmentWord();

   [GeneratedRegex(@"\(\s*(?<n>\d{1,2})\s*(?:/|DE)\s*(?<t>\d{1,2})\s*\)", RegexOptions.IgnoreCase)]
   private static partial Regex InstallmentParenthesis();

   [GeneratedRegex(@"(?<![\d/])(?<n>\d{1,2})\s*(?:/|\sDE\s)\s*(?<t>\d{1,2})$", RegexOptions.IgnoreCase)]
   private static partial Regex InstallmentTrailing();

   [GeneratedRegex(@"(?<n>\d{1,2})\s*(?:/|DE)\s*(?<t>\d{1,2})", RegexOptions.IgnoreCase)]
   private static partial Regex Fraction();

   [GeneratedRegex(@"^\d[\d.,]*$")]
   private static partial Regex Digits();

   [GeneratedRegex(@"^(?<y>\d{4})-(?<m>\d{1,2})-(?<d>\d{1,2})(?:[T ].*)?$")]
   private static partial Regex IsoDate();

   [GeneratedRegex(@"^(?<d>\d{1,2})[/.\-](?<m>\d{1,2})(?:[/.\-](?<y>\d{2}|\d{4}))?$")]
   private static partial Regex NumericDate();

   [GeneratedRegex(@"^(?<d>\d{1,2})\s+(?:de\s+)?(?<m>[A-Za-zçÇ]{3,9})\.?(?:\s+(?:de\s+)?(?<y>\d{4}))?$", RegexOptions.IgnoreCase)]
   private static partial Regex NamedDate();

   [GeneratedRegex(@"\s+")]
   private static partial Regex Spaces();

   /// <summary>The card a purchase was made with, printed before the shop as "•••• 1234" or "**** 1234".</summary>
   [GeneratedRegex(@"^\s*(?:[•●·∙*]{2,}|X{4})\s*(?<card>\d{4})\s+(?=\S)", RegexOptions.IgnoreCase)]
   private static partial Regex MaskedCard();

   /// <summary>A line that only names a card: "CARTÃO 1234****5678", "Cartão final 5678".</summary>
   [GeneratedRegex(@"^\s*CART[AÃ]O\s+(?:FINAL\s+|\d{4}\s*)?[*•●·∙X\s]*(?<card>\d{4})\s*$", RegexOptions.IgnoreCase)]
   private static partial Regex CardHeading();
}

/// <summary>
/// Compares descriptions the way a person would: "PAG*PADARIAPAOQUENTE 0123 SAO PAULO BR" and "Padaria Pão Quente"
/// are the same place. Case, accents, punctuation, numbers and the prefixes of payment processors are ignored.
/// </summary>
public static class StatementText
{
   private static readonly HashSet<string> Noise =
      ["DE", "DA", "DO", "DAS", "DOS", "EM", "COM", "LTDA", "SA", "ME", "EIRELI", "PAG", "PG", "MP", "EC", "BR", "COMPRA", "CARTAO"];

   /// <summary>Upper case, without accents or punctuation.</summary>
   public static string Normalize(string? text)
   {
      var builder = new StringBuilder();
      foreach (var c in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
      {
         if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
         builder.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
      }
      return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
   }

   /// <summary>The words that identify the description: no numbers, codes or filler.</summary>
   public static string[] Tokens(string? text) =>
      [.. Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
         .Where(x => x.Length > 1 && !Noise.Contains(x) && x.Count(char.IsDigit) * 2 < x.Length)
         .Distinct()];

   /// <summary>What a statement description is remembered by.</summary>
   public static string Key(string? text) => string.Join(' ', Tokens(text));

   /// <summary>From 0 (nothing in common) to 1 (same words). A word also matches a longer one that starts with it.</summary>
   public static decimal Similarity(string[] a, string[] b)
   {
      if (a.Length == 0 || b.Length == 0) return 0;
      var (small, large) = a.Length <= b.Length ? (a, b) : (b, a);
      var matches = small.Count(word => large.Any(other => Same(word, other)));
      if (matches == 0) return 0;
      var contained = (decimal)matches / small.Length * 0.9m;
      var dice = 2m * matches / (a.Length + b.Length);
      return Math.Round(Math.Max(contained, dice), 2);
   }

   public static decimal Similarity(string? a, string? b) => Similarity(Tokens(a), Tokens(b));

   private static bool Same(string a, string b) =>
      a == b || (Math.Min(a.Length, b.Length) >= 4 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)));
}
