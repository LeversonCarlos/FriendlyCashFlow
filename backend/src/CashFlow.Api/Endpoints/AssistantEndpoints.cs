using CashFlow.Application.Abstractions;
using CashFlow.Application.Assistant;

namespace CashFlow.Api.Endpoints;

public sealed record AssistantModelsRequest(string? Provider, string? Endpoint = null, string? ApiKey = null);
public sealed record SaveAssistantRequest(string? Provider, string? Model, string? Endpoint = null, string? ApiKey = null);

internal static class AssistantEndpoints
{
   public static void MapAssistant(this RouteGroupBuilder api)
   {
      var assistant = api.MapGroup("/assistant").WithTags("Assistant");

      assistant.MapGet("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new GetAssistantQuery(), ct))
         .WithSummary("Language model in use")
         .WithDescription("`source` is `workspace` or `installation` (server configuration). The key is never returned, only its last characters and the registration date.");

      assistant.MapPost("/models", (AssistantModelsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ListAssistantModelsQuery(body.Provider, body.Endpoint, body.ApiKey), ct))
         .WithSummary("List the models available to a key")
         .WithDescription("Nothing is stored. Without `apiKey`, uses the key already registered for the provider. The list is empty for providers that do not publish one.");

      assistant.MapPut("", (SaveAssistantRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SaveAssistantCommand(body.Provider, body.Model, body.Endpoint, body.ApiKey), ct))
         .WithSummary("Set the language model of the workspace")
         .WithDescription("`provider` is one of the `providers` of `GET /assistant`. The model is called once before saving, and the key is stored encrypted. Without `apiKey`, keeps the one already registered for the provider.");

      assistant.MapDelete("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.NoContent(new RemoveAssistantCommand(), ct))
         .WithSummary("Remove the language model of the workspace and its key");
   }
}
