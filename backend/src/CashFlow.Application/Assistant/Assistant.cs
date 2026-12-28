using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Assistant;

/// <summary>
/// A language model for what the rules of the application do not read by themselves, such as the statement
/// of a bank that lays it out its own way. It is off until someone sets it: for the whole installation here,
/// or for one workspace on the settings screen. Whatever is sent to it leaves the installation, so nothing
/// is ever sent unless the person asks.
/// </summary>
public sealed class AssistantOptions
{
   public const string Section = "Assistant";

   /// <summary>
   /// Base address of an API that speaks the chat completions protocol of OpenAI, which most providers and
   /// local runners do: <c>https://api.deepseek.com/v1</c>, <c>http://localhost:11434/v1</c>.
   /// </summary>
   public string Endpoint { get; set; } = "";

   /// <summary>Sent as a bearer token. A model running on the same machine usually needs none.</summary>
   public string ApiKey { get; set; } = "";

   public string Model { get; set; } = "";

   public int TimeoutSeconds { get; set; } = 90;

   /// <summary>A longer text is refused, not cut: half a statement reconciles wrongly.</summary>
   public int MaxCharacters { get; set; } = 120_000;

   /// <summary>
   /// Lets the owner of a workspace point the assistant at any address. Off by default: where strangers
   /// can open accounts, it would let them make this server call addresses only the server can reach.
   /// </summary>
   public bool AllowCustomEndpoint { get; set; }

   /// <summary>The assistant of the installation, for the workspaces that did not set their own.</summary>
   public AssistantConnection? Connection =>
      !string.IsNullOrWhiteSpace(Model) && AssistantProviders.IsAddress(Endpoint) ? new AssistantConnection(Endpoint.Trim(), Model.Trim(), ApiKey.Trim()) : null;
}

/// <summary>Where a model answers, which one, and the key that opens it.</summary>
public sealed record AssistantConnection(string Endpoint, string Model, string ApiKey)
{
   public string Host => new Uri(Endpoint).Host;

   // A record prints its members, and this one holds a key: it says where it points and nothing else.
   public override string ToString() => $"{Model} @ {Host}";
}

/// <summary>The providers whose address is known. Anything else is "custom" and needs the installation to allow it.</summary>
public static class AssistantProviders
{
   public const string Custom = "custom";

   private static readonly Dictionary<string, string> Endpoints = new(StringComparer.OrdinalIgnoreCase)
   {
      ["deepseek"] = "https://api.deepseek.com/v1",
      ["gemini"] = "https://generativelanguage.googleapis.com/v1beta/openai",
      ["openai"] = "https://api.openai.com/v1",
      ["anthropic"] = "https://api.anthropic.com/v1"
   };

   public static IReadOnlyCollection<string> Known => Endpoints.Keys;

   public static string? EndpointOf(string provider) => Endpoints.GetValueOrDefault(provider);

   public static bool IsAddress(string? endpoint) =>
      Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var address)
      && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);
}

/// <summary>Why the model could not be used, in terms a person can act on. Never carries what the service wrote.</summary>
public enum AssistantFailure
{
   /// <summary>The key was refused.</summary>
   Unauthorized,

   /// <summary>The address is right but the model does not exist there.</summary>
   UnknownModel,

   /// <summary>The limit of the plan was reached.</summary>
   RateLimited,

   /// <summary>No answer: the address is wrong, the service is down, or it took too long.</summary>
   Unreachable,

   /// <summary>It answered, with something that is not what was asked for.</summary>
   Unreadable
}

public sealed class AssistantException(AssistantFailure failure, Exception? inner = null) : Exception($"The assistant failed: {failure}.", inner)
{
   public AssistantFailure Failure { get; } = failure;
}

/// <summary>A language model behind the chat completions protocol. Implemented at the edge, where the HTTP client is.</summary>
public interface ILanguageModel
{
   /// <summary>Sends instructions and a piece of content, and returns what the model wrote, expected to be JSON.</summary>
   /// <exception cref="AssistantException">The service did not answer, refused the key, or answered nothing.</exception>
   Task<string> AskAsync(AssistantConnection connection, string instructions, string content, CancellationToken ct);

   /// <summary>The models the key can use, by name.</summary>
   /// <exception cref="AssistantException">The service did not answer or refused the key.</exception>
   Task<IReadOnlyList<string>> ModelsAsync(AssistantConnection connection, CancellationToken ct);
}

/// <summary>Keeps a secret unreadable at rest.</summary>
public interface ISecretProtector
{
   string Protect(string secret);

   /// <summary>Null when it cannot be read back: it was protected with another key of the installation, or tampered with.</summary>
   string? Unprotect(string cipher);
}

/// <param name="Source"><c>workspace</c> when set on the settings screen, <c>installation</c> when it comes from the server's configuration.</param>
/// <param name="Host">Where what is sent goes; shown to the person before they decide to send anything.</param>
/// <param name="KeyHint">The last characters of the registered key.</param>
/// <param name="KeyRegisteredAt">When that key was registered, in UTC.</param>
/// <param name="KeyUnreadable">A key is stored but can no longer be read (the secret of the installation changed): it has to be registered again.</param>
/// <param name="Providers">The providers that can be chosen here, <c>custom</c> included when the installation allows any address.</param>
public sealed record AssistantDto(
   bool Available, string? Source, string? Provider, string? Host, string? Model,
   string? KeyHint, DateTime? KeyRegisteredAt, bool KeyUnreadable, IReadOnlyList<string> Providers);

/// <summary>Finds the assistant in force for the workspace: its own, or the one of the installation.</summary>
public sealed class AssistantDirectory(IAppDbContext db, ISecretProtector protector, IOptions<AssistantOptions> options)
{
   public async Task<(AssistantDto Info, AssistantConnection? Connection)> CurrentAsync(CancellationToken ct)
   {
      var providers = Providers();
      var own = await db.AssistantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
      if (own is not null)
      {
         var key = own.KeyCipher.Length == 0 ? "" : protector.Unprotect(own.KeyCipher);
         var connection = key is null ? null : new AssistantConnection(own.Endpoint, own.Model, key);
         return (new AssistantDto(connection is not null, "workspace", own.Provider, new Uri(own.Endpoint).Host, own.Model,
            own.KeyHint, own.KeyRegisteredAt, key is null, providers), connection);
      }

      return options.Value.Connection is { } shared
         ? (new AssistantDto(true, "installation", null, shared.Host, shared.Model, null, null, false, providers), shared)
         : (new AssistantDto(false, null, null, null, null, null, null, false, providers), null);
   }

   public List<string> Providers() =>
      [.. AssistantProviders.Known, .. options.Value.AllowCustomEndpoint ? [AssistantProviders.Custom] : Array.Empty<string>()];

   /// <summary>The address of a provider that can be chosen here; a validation error for any other.</summary>
   public string EndpointOf(string? provider, string? endpoint)
   {
      provider = (provider ?? "").Trim().ToLowerInvariant();
      if (AssistantProviders.EndpointOf(provider) is { } known) return known;
      if (provider != AssistantProviders.Custom || !options.Value.AllowCustomEndpoint) throw Errors.Validation("provider", "Escolha um dos provedores disponíveis.");
      return AssistantProviders.IsAddress(endpoint)
         ? endpoint!.Trim().TrimEnd('/')
         : throw Errors.Validation("endpoint", "Informe o endereço do provedor, começando por https:// ou http://.");
   }

   /// <summary>What a failure of the model means to the person who is setting it up.</summary>
   public static AppException Explain(AssistantException error, string field) => error.Failure switch
   {
      AssistantFailure.Unauthorized => Errors.Validation(field, "O provedor recusou a chave. Confira se ela foi copiada inteira e se ainda vale."),
      AssistantFailure.UnknownModel => Errors.Validation("model", "O provedor não conhece este modelo."),
      AssistantFailure.RateLimited => Errors.Validation(field, "O provedor recusou por limite de uso ou falta de crédito na conta."),
      AssistantFailure.Unreachable => Errors.Validation(field, "O provedor não respondeu. Tente de novo em instantes."),
      _ => Errors.Validation(field, "O provedor respondeu de um jeito que não deu para entender.")
   };
}

public sealed record GetAssistantQuery : IQuery<AssistantDto>;

/// <summary>Asks a provider which models a key can use; empty when the provider keeps no list. Nothing is stored.</summary>
/// <param name="ApiKey">The key being registered; omitted, the one already stored for the same provider is used.</param>
[RequireRole(WorkspaceRole.Owner)]
public sealed record ListAssistantModelsQuery(string? Provider, string? Endpoint = null, string? ApiKey = null) : IQuery<IReadOnlyList<string>>;

/// <summary>
/// Sets the assistant of the workspace. The model is called once before anything is stored: what is saved
/// is known to work.
/// </summary>
/// <param name="ApiKey">Omitted keeps the key already stored, when the provider is the same.</param>
[RequireRole(WorkspaceRole.Owner)]
public sealed record SaveAssistantCommand(string? Provider, string? Model, string? Endpoint = null, string? ApiKey = null) : ICommand<AssistantDto>;

/// <summary>Removes the assistant of the workspace, key included; the one of the installation, if any, is in force again.</summary>
[RequireRole(WorkspaceRole.Owner)]
public sealed record RemoveAssistantCommand : ICommand<Unit>;

internal sealed class GetAssistantHandler(AssistantDirectory directory) : IRequestHandler<GetAssistantQuery, AssistantDto>
{
   public async Task<AssistantDto> Handle(GetAssistantQuery request, CancellationToken ct) => (await directory.CurrentAsync(ct)).Info;
}

/// <summary>What setting up and probing have in common: the address of the provider and the key that goes with it.</summary>
internal sealed class AssistantKeys(IAppDbContext db, ISecretProtector protector, AssistantDirectory directory)
{
   /// <returns>The address, the key to use, and whether that key is a new one.</returns>
   public async Task<(string Endpoint, string Key, bool NewKey)> ResolveAsync(string? provider, string? endpoint, string? apiKey, CancellationToken ct)
   {
      var address = directory.EndpointOf(provider, endpoint);
      var key = apiKey?.Trim() ?? "";
      if (key.Length > 0) return (address, key, true);

      // Without a key in hand, the stored one serves, as long as it would go to the same place it was registered for.
      var stored = await db.AssistantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
      if (stored is not null && stored.Endpoint == address && stored.KeyCipher.Length > 0 && protector.Unprotect(stored.KeyCipher) is { } kept)
         return (address, kept, false);

      // A model on the same machine has no key; a provider on the internet always does.
      return AssistantProviders.EndpointOf((provider ?? "").Trim()) is null
         ? (address, "", false)
         : throw Errors.Validation("apiKey", "Informe a chave do provedor.");
   }
}

internal sealed class ListAssistantModelsHandler(AssistantKeys keys, ILanguageModel model) : IRequestHandler<ListAssistantModelsQuery, IReadOnlyList<string>>
{
   public async Task<IReadOnlyList<string>> Handle(ListAssistantModelsQuery request, CancellationToken ct)
   {
      var (endpoint, key, _) = await keys.ResolveAsync(request.Provider, request.Endpoint, request.ApiKey, ct);
      try
      {
         return await model.ModelsAsync(new AssistantConnection(endpoint, "", key), ct);
      }
      // Not every service lists its models. One that has no such address has not refused the key:
      // the list comes empty, the model is typed by hand, and saving is what tries the key for real.
      catch (AssistantException error) when (error.Failure is AssistantFailure.UnknownModel)
      {
         return [];
      }
      catch (AssistantException error)
      {
         throw AssistantDirectory.Explain(error, "apiKey");
      }
   }
}

internal sealed class SaveAssistantHandler(
   IAppDbContext db, ICurrentUser user, AssistantKeys keys, AssistantDirectory directory, ISecretProtector protector,
   ILanguageModel model, AuditTrail audit, DateConvention dates)
   : IRequestHandler<SaveAssistantCommand, AssistantDto>
{
   private const int HintLength = 4;

   public async Task<AssistantDto> Handle(SaveAssistantCommand request, CancellationToken ct)
   {
      var provider = (request.Provider ?? "").Trim().ToLowerInvariant();
      var name = (request.Model ?? "").Trim();
      if (name.Length == 0) throw Errors.Validation("model", "Informe o modelo.");
      var (endpoint, key, newKey) = await keys.ResolveAsync(provider, request.Endpoint, request.ApiKey, ct);

      try
      {
         await model.AskAsync(new AssistantConnection(endpoint, name, key), """Answer with the JSON object {"ok":true} and nothing else.""", "ping", ct);
      }
      catch (AssistantException error)
      {
         throw AssistantDirectory.Explain(error, "apiKey");
      }

      var setting = await db.AssistantSettings.FirstOrDefaultAsync(ct);
      if (setting is null) db.AssistantSettings.Add(setting = AssistantSetting.For(user.ResourceId));
      setting.Use(provider, endpoint, name, dates.UtcNow);
      if (newKey || setting.KeyCipher.Length == 0)
         setting.RegisterKey(key.Length == 0 ? "" : protector.Protect(key), key.Length > HintLength * 2 ? key[^HintLength..] : "", dates.UtcNow);

      var host = new Uri(endpoint).Host;
      audit.Record("assistant.save", user.ResourceId, $"{name} · {host}");
      return new AssistantDto(true, "workspace", provider, host, name, setting.KeyHint, setting.KeyRegisteredAt, false, directory.Providers());
   }
}

internal sealed class RemoveAssistantHandler(IAppDbContext db, ICurrentUser user, AuditTrail audit) : IRequestHandler<RemoveAssistantCommand, Unit>
{
   public async Task<Unit> Handle(RemoveAssistantCommand request, CancellationToken ct)
   {
      var setting = await db.AssistantSettings.FirstOrDefaultAsync(ct);
      if (setting is null) return Unit.Value;
      db.AssistantSettings.Remove(setting);
      audit.Record("assistant.remove", user.ResourceId, $"{setting.Model} · {new Uri(setting.Endpoint).Host}");
      return Unit.Value;
   }
}
