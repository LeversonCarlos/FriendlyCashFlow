using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CashFlow.Application.Assistant;

public sealed class AssistantOptions
{
   public const string Section = "Assistant";

   public string Endpoint { get; set; } = "";

   public string ApiKey { get; set; } = "";

   public string Model { get; set; } = "";

   public int TimeoutSeconds { get; set; } = 90;

   public int MaxCharacters { get; set; } = 120_000;

   /// <summary>Off by default: with open registration, a stranger could make this server call internal addresses.</summary>
   public bool AllowCustomEndpoint { get; set; }

   public AssistantConnection? Connection =>
      !string.IsNullOrWhiteSpace(Model) && AssistantProviders.IsAddress(Endpoint) ? new AssistantConnection(Endpoint.Trim(), Model.Trim(), ApiKey.Trim()) : null;
}

public sealed record AssistantConnection(string Endpoint, string Model, string ApiKey)
{
   public string Host => new Uri(Endpoint).Host;

   public override string ToString() => $"{Model} @ {Host}";
}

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

public enum AssistantFailure
{
   Unauthorized,

   UnknownModel,

   RateLimited,

   Unreachable,

   Unreadable
}

public sealed class AssistantException(AssistantFailure failure, Exception? inner = null) : Exception($"The assistant failed: {failure}.", inner)
{
   public AssistantFailure Failure { get; } = failure;
}

public interface ILanguageModel
{
   Task<string> AskAsync(AssistantConnection connection, string instructions, string content, CancellationToken ct);

   Task<IReadOnlyList<string>> ModelsAsync(AssistantConnection connection, CancellationToken ct);
}

public interface ISecretProtector
{
   string Protect(string secret);

   string? Unprotect(string cipher);
}

public sealed record AssistantDto(
   bool Available, string? Source, string? Provider, string? Host, string? Model,
   string? KeyHint, DateTime? KeyRegisteredAt, bool KeyUnreadable, IReadOnlyList<string> Providers);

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

   public string EndpointOf(string? provider, string? endpoint)
   {
      provider = (provider ?? "").Trim().ToLowerInvariant();
      if (AssistantProviders.EndpointOf(provider) is { } known) return known;
      if (provider != AssistantProviders.Custom || !options.Value.AllowCustomEndpoint) throw Errors.Validation("provider", "Escolha um dos provedores disponíveis.");
      return AssistantProviders.IsAddress(endpoint)
         ? endpoint!.Trim().TrimEnd('/')
         : throw Errors.Validation("endpoint", "Informe o endereço do provedor, começando por https:// ou http://.");
   }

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

[RequireRole(WorkspaceRole.Owner)]
public sealed record ListAssistantModelsQuery(string? Provider, string? Endpoint = null, string? ApiKey = null) : IQuery<IReadOnlyList<string>>;

[RequireRole(WorkspaceRole.Owner)]
public sealed record SaveAssistantCommand(string? Provider, string? Model, string? Endpoint = null, string? ApiKey = null) : ICommand<AssistantDto>;

[RequireRole(WorkspaceRole.Owner)]
public sealed record RemoveAssistantCommand : ICommand<Unit>;

internal sealed class GetAssistantHandler(AssistantDirectory directory) : IRequestHandler<GetAssistantQuery, AssistantDto>
{
   public async Task<AssistantDto> Handle(GetAssistantQuery request, CancellationToken ct) => (await directory.CurrentAsync(ct)).Info;
}

internal sealed class AssistantKeys(IAppDbContext db, ISecretProtector protector, AssistantDirectory directory)
{
   public async Task<(string Endpoint, string Key, bool NewKey)> ResolveAsync(string? provider, string? endpoint, string? apiKey, CancellationToken ct)
   {
      var address = directory.EndpointOf(provider, endpoint);
      var key = apiKey?.Trim() ?? "";
      if (key.Length > 0) return (address, key, true);

      // The stored key is only reused for the address it was registered for.
      var stored = await db.AssistantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
      if (stored is not null && stored.Endpoint == address && stored.KeyCipher.Length > 0 && protector.Unprotect(stored.KeyCipher) is { } kept)
         return (address, kept, false);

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
