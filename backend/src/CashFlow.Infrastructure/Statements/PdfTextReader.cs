using System.Text;
using CashFlow.Application.Statements;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace CashFlow.Infrastructure.Statements;

internal sealed class PdfTextReader(ILogger<PdfTextReader> logger) : IPdfTextReader
{
   private const int MaxPages = 60;

   /// <summary>In points.</summary>
   private const double SameLine = 2.5;

   public string? Read(byte[] file)
   {
      try
      {
         using var document = PdfDocument.Open(file);
         var text = new StringBuilder();
         foreach (var page in document.GetPages().Take(MaxPages))
         {
            var line = new List<Word>();
            foreach (var word in page.GetWords().OrderByDescending(x => x.BoundingBox.Bottom))
            {
               if (line.Count > 0 && Math.Abs(line[0].BoundingBox.Bottom - word.BoundingBox.Bottom) > SameLine) Flush(line, text);
               line.Add(word);
            }
            Flush(line, text);
         }
         return text.ToString();
      }
      catch (Exception exception)
      {
         logger.LogInformation("A PDF statement could not be read: {Reason}", exception.GetType().Name);
         return null;
      }
   }

   private static void Flush(List<Word> line, StringBuilder text)
   {
      if (line.Count == 0) return;
      text.AppendLine(string.Join(' ', line.OrderBy(x => x.BoundingBox.Left).Select(x => x.Text)));
      line.Clear();
   }
}
