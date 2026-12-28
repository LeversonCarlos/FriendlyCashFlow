using CashFlow.Application.Abstractions;
using CashFlow.Application.Assistant;

namespace CashFlow.Api.Endpoints;

public sealed record AssistantModelsRequest(string? Provider, string? Endpoint = null, string? ApiKey = null);
public sealed record SaveAssistantRequest(string? Provider, string? Model, string? Endpoint = null, string? ApiKey = null);

/// <summary>The language model of the workspace: which one is in force and how it is set.</summary>
internal static class AssistantEndpoints
{
   public static void MapAssistant(this RouteGroupBuilder api)
   {
      var assistant = api.MapGroup("/assistant").WithTags("Assistant");

      assistant.MapGet("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.Send(new GetAssistantQuery(), ct))
         .WithSummary("The language model in force: whether there is one, whose it is and where it sends what it reads")
         .WithDescription("`source` is `workspace` when it was set here and `installation` when it comes from the server's configuration. The key is never returned: only its last characters and the day it was registered.");

      assistant.MapPost("/models", (AssistantModelsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new ListAssistantModelsQuery(body.Provider, body.Endpoint, body.ApiKey), ct))
         .WithSummary("Ask a provider which models a key can use")
         .WithDescription("Checks a key before it is saved. Nothing is stored. Without `apiKey`, the key already registered for the same provider is used. The list comes empty from a provider that keeps none: the model is then named by hand.");

      assistant.MapPut("", (SaveAssistantRequest body, IDispatcher dispatcher, CancellationToken ct) =>
            dispatcher.Send(new SaveAssistantCommand(body.Provider, body.Model, body.Endpoint, body.ApiKey), ct))
         .WithSummary("Set the language model of the workspace")
         .WithDescription("`provider` is one of the `providers` of `GET /assistant`. The model is called once before saving, and the key is stored encrypted. Without `apiKey`, the one already registered for the same provider is kept.");

      assistant.MapDelete("", (IDispatcher dispatcher, CancellationToken ct) => dispatcher.NoContent(new RemoveAssistantCommand(), ct))
         .WithSummary("Remove the language model of the workspace, key included");
   }
}
