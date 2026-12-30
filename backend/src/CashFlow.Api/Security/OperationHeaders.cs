using CashFlow.Application.Accounts;
using CashFlow.Application.Auditing;
using CashFlow.Application.Common;
using CashFlow.Domain.Auditing;

namespace CashFlow.Api.Security;

/// <summary>
/// Reads the round of work a request belongs to. A client that makes many calls for one purpose sends the
/// same <c>X-Operation-Id</c> in all of them, so the audit trail can show, and undo, the round as a whole.
/// </summary>
internal static class OperationHeaders
{
   public const string Id = "X-Operation-Id";
   public const string Note = "X-Operation-Note";

   public static void UseOperationContext(this WebApplication app) => app.Use(async (context, next) =>
   {
      if (!context.Request.Path.StartsWithSegments("/api"))
      {
         await next(context);
         return;
      }

      var id = context.Request.Headers[Id].ToString().Trim();
      if (id.Length > 0 && !OperationContext.IsValidId(id))
         throw Errors.Validation(Id, "O identificador da operação deve ter de 1 a 64 caracteres: letras, números, ponto, hífen ou sublinhado.");

      // Headers are ASCII; a note with accents arrives percent-encoded.
      var note = Uri.UnescapeDataString(context.Request.Headers[Note].ToString()).Trim();
      if (!OperationContext.IsValidNote(note))
         throw Errors.Validation(Note, "A nota da operação deve ter no máximo {0} caracteres.", AuditLog.OperationNoteMaxLength);

      var operation = context.RequestServices.GetRequiredService<OperationContext>();
      operation.Use(id, note);
      if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
         context.Response.Headers[Id] = operation.Id;
      await next(context);
   });

   /// <summary>
   /// A reading counts the accounts in use; <c>includeInactive=true</c> on it counts the ones taken out of use too.
   /// It is a way of looking, asked for by each reading, and changes nothing that is kept.
   /// </summary>
   public static void UseCountedAccounts(this WebApplication app) => app.Use(async (context, next) =>
   {
      if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path.StartsWithSegments("/api")
         && bool.TryParse(context.Request.Query[CountedAccounts.Parameter], out var include) && include)
         context.RequestServices.GetRequiredService<CountedAccounts>().WithInactive();
      await next(context);
   });
}
