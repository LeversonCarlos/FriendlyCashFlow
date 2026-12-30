using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CashFlow.Api;

internal static class Documentation
{
   private const string Description = """
      Personal and family finance API.

      **Authentication.** Send `Authorization: Bearer <token>`. People sign in at `/auth/login` and receive a
      short-lived session token. Scripts, integrations and AI agents use a **personal access token** (`fcf_…`)
      created in *Settings → API tokens*: it is bound to one workspace, is read-only or read-write, and can never
      manage people, tokens or passwords.

      **For AI agents.** Start with `GET /me` (permissions), `GET /accounts` and `GET /categories` (ids), then
      `GET /dashboard` for the overall picture. Before recording an entry, call `GET /patterns?type=expense&text=…`
      to reuse the category the workspace already gives to that description. Amounts are always positive; the
      `type` (`expense` / `income`) gives the sign. Dates are calendar dates (`yyyy-MM-dd`).

      **Accounts out of use.** Figures, charts and totals count the accounts in use. Add `includeInactive=true`
      to a reading to count the ones taken out of use as well, in that reading alone.

      **Languages.** Messages follow `Accept-Language`: `pt-BR` (default) or `en-US`.

      **Errors** follow RFC 9457 (`application/problem+json`) with a stable `code` and, for invalid input, `errors` per field.
      """;

   public static void AddApiDocumentation(this IServiceCollection services) => services.AddOpenApi("v1", options =>
   {
      options.AddDocumentTransformer((document, _, _) =>
      {
         document.Info = new OpenApiInfo { Title = "Friendly Cash Flow API", Version = "v1", Description = Description };
         document.Components ??= new OpenApiComponents();
         document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
         document.Components.SecuritySchemes["bearer"] = new OpenApiSecurityScheme
         {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            Description = "Session token or personal access token (fcf_…)."
         };
         document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("bearer", document)] = [] }];
         return Task.CompletedTask;
      });
   });
}
