using CashFlow.Application.Common;
using CashFlow.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CashFlow.Api.Security;

/// <summary>
/// Turns failures into RFC 9457 problem details. Business failures keep their message, already in the
/// caller's language, and a stable <c>code</c>; anything unexpected is logged and answered without details.
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
   public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
   {
      var problem = exception switch
      {
         AppException app => Describe(app.Status, app.Code, app.Message, app.Errors),
         DomainException domain => Describe(domain),
         BadHttpRequestException bad => Describe(bad.StatusCode, "bad_request", Loc.T("Requisição inválida."), null),
         OperationCanceledException when context.RequestAborted.IsCancellationRequested => null,
         _ => Unexpected(exception)
      };
      if (problem is null) return true;

      context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
      return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem, Exception = exception });
   }

   private static ProblemDetails Describe(DomainException exception)
   {
      var message = Loc.T(exception.Message, exception.Args);
      var errors = exception.Field is null ? null : new Dictionary<string, string[]> { [exception.Field] = [message] };
      return Describe(StatusCodes.Status400BadRequest, "validation", message, errors);
   }

   private static ProblemDetails Describe(int status, string code, string message, IDictionary<string, string[]>? errors)
   {
      var problem = new ProblemDetails { Status = status, Title = message };
      problem.Extensions["code"] = code;
      if (errors is not null) problem.Extensions["errors"] = errors;
      return problem;
   }

   private ProblemDetails Unexpected(Exception exception)
   {
      logger.LogError(exception, "Unhandled failure");
      return Describe(StatusCodes.Status500InternalServerError, "unexpected", Loc.T("Ocorreu um erro inesperado. Tente novamente."), null);
   }
}

internal static class SecurityHeaders
{
   // The API returns data only; the single-page app and the API reference need to load their own assets.
   private const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'";
   private const string AppPolicy =
      "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; " +
      "connect-src 'self'; manifest-src 'self'; worker-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
   private const string DocsPolicy =
      "default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval' https://cdn.jsdelivr.net; style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
      "img-src 'self' data: https:; font-src 'self' data: https:; connect-src 'self'; frame-ancestors 'none'";

   public static void UseSecurityHeaders(this WebApplication app) => app.Use(async (context, next) =>
   {
      var path = context.Request.Path;
      var isApi = path.StartsWithSegments("/api");
      var headers = context.Response.Headers;
      headers.XContentTypeOptions = "nosniff";
      headers.XFrameOptions = "DENY";
      headers["Referrer-Policy"] = "no-referrer";
      headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
      headers["Cross-Origin-Opener-Policy"] = "same-origin";
      headers.ContentSecurityPolicy = isApi ? ApiPolicy : path.StartsWithSegments("/docs") ? DocsPolicy : AppPolicy;

      // Financial data must never be kept by shared caches or the browser's disk cache.
      if (isApi) headers.CacheControl = "no-store";
      await next(context);
   });
}
