namespace CashFlow.Application.Common;

/// <summary>
/// A request that cannot be fulfilled, already worded for the caller's language.
/// <see cref="Code"/> is stable and machine readable; <see cref="Status"/> is the HTTP status it maps to.
/// </summary>
public class AppException(int status, string code, string message, params object?[] args) : Exception(Loc.T(message, args))
{
   public int Status { get; } = status;
   public string Code { get; } = code;

   /// <summary>Messages per input field, when the failure is about the input.</summary>
   public IDictionary<string, string[]>? Errors { get; init; }
}

public static class Errors
{
   /// <param name="what">Singular noun in pt-BR, e.g. "Conta".</param>
   public static AppException NotFound(string what) =>
      new(404, "not_found", "{0}: registro não encontrado.", Loc.T(what));

   public static AppException Validation(string field, string message, params object?[] args) =>
      new(400, "validation", message, args) { Errors = new Dictionary<string, string[]> { [field] = [Loc.T(message, args)] } };

   public static AppException Validation(IDictionary<string, string[]> errors) =>
      new(400, "validation", "Há campos inválidos.") { Errors = errors };

   public static AppException Conflict(string message, params object?[] args) => new(409, "conflict", message, args);

   public static AppException Forbidden(string message = "Você não tem permissão para esta operação.") => new(403, "forbidden", message);

   public static AppException Unauthorized(string message = "Autenticação necessária.") => new(401, "unauthorized", message);

   public static AppException Locked(string message) => new(423, "locked", message);
}
