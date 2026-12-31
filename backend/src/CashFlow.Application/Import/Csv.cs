using System.Text;

namespace CashFlow.Application.Import;

public static class CsvLayout
{
   public static readonly string[] Columns =
   [
      "CategoryText", "Description", "DueDate", "Value", "IsPaid", "AccountsText", "AccountsType", "AccountsDueDay",
      "AccountsActive", "RecurrencyID", "RecurrencyItem", "RecurrencyTotal", "PatternID", "TransferID"
   ];

   public const string DateFormat = "yyyy-MM-dd HH:mm:ss.fffffff";

   /// <summary>Missing value in the exports of SQL Server tools.</summary>
   public const string Null = "NULL";
}

public static class Csv
{
   public static IEnumerable<string[]> Read(TextReader reader)
   {
      var fields = new List<string>();
      var field = new StringBuilder();
      var quoted = false;
      var any = false;

      int read;
      while ((read = reader.Read()) >= 0)
      {
         var c = (char)read;
         any = true;
         if (quoted)
         {
            if (c != '"') field.Append(c);
            else if (reader.Peek() == '"')
            {
               field.Append('"');
               reader.Read();
            }
            else quoted = false;
            continue;
         }

         switch (c)
         {
            case '"' when field.Length == 0:
               quoted = true;
               break;
            case ',':
               fields.Add(field.ToString());
               field.Clear();
               break;
            case '\r':
               break;
            case '\n':
               fields.Add(field.ToString());
               field.Clear();
               yield return [.. fields];
               fields.Clear();
               any = false;
               break;
            default:
               field.Append(c);
               break;
         }
      }

      if (!any) yield break;
      fields.Add(field.ToString());
      yield return [.. fields];
   }

   public static string Escape(string? value)
   {
      if (value is null) return CsvLayout.Null;
      return value.AsSpan().IndexOfAny(",\"\r\n") < 0 ? value : $"\"{value.Replace("\"", "\"\"")}\"";
   }
}
