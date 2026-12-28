using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CashFlow.Application.Assistant;
using Microsoft.Extensions.Logging;

namespace CashFlow.Infrastructure.Assistant;

/// <summary>
/// Talks to a language model over the chat completions protocol of OpenAI, which DeepSeek, Gemini, Claude
/// and local runners such as Ollama also speak. What goes out is the instructions and the content it is
/// given, and the key as a bearer token: nothing about who is asking. Whatever a failing service writes
/// back is thrown away, because it may echo what was sent: the most that is done with it is to look for
/// the words that tell a refused key from a refused request.
/// </summary>
internal sealed class ChatModelClient(HttpClient http, ILogger<ChatModelClient> logger) : ILanguageModel
{
   /// <summary>A statement of thousands of lines answers in well under this; more is not an answer to the question.</summary>
   public const int MaxResponseBytes = 4 * 1024 * 1024;

   private const int MaxModels = 300;
   private const int MaxRefusalBytes = 4 * 1024;
   /// <summary>How a service that answers 400 to a bad key names it: Gemini does, where the others answer 401.</summary>
   private static readonly string[] KeyWords = ["api key", "api_key", "apikey"];
   private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

   public async Task<string> AskAsync(AssistantConnection connection, string instructions, string content, CancellationToken ct)
   {
      // No temperature: some models only take their own, and refuse a request that sets another.
      var body = new ChatRequest(connection.Model, [new ChatMessage("system", instructions), new ChatMessage("user", content)], new ResponseFormat("json_object"));
      var answer = await SendAsync<ChatResponse>(connection, HttpMethod.Post, "chat/completions", JsonContent.Create(body, options: Wire), ct);
      return answer?.Choices?.FirstOrDefault()?.Message?.Content is { Length: > 0 } text
         ? text
         : throw new AssistantException(AssistantFailure.Unreadable);
   }

   public async Task<IReadOnlyList<string>> ModelsAsync(AssistantConnection connection, CancellationToken ct)
   {
      var answer = await SendAsync<ModelList>(connection, HttpMethod.Get, "models", null, ct);
      var names = (answer?.Data ?? [])
         .Select(x => x.Id?.Trim() ?? "")
         // Gemini lists its models as "models/name" and takes them by "name".
         .Select(x => x.StartsWith("models/", StringComparison.Ordinal) ? x["models/".Length..] : x)
         .Where(x => x.Length is > 0 and <= 120)
         .Distinct(StringComparer.Ordinal)
         .Order(StringComparer.Ordinal)
         .Take(MaxModels)
         .ToList();
      return names.Count > 0 ? names : throw new AssistantException(AssistantFailure.Unreadable);
   }

   private async Task<T?> SendAsync<T>(AssistantConnection connection, HttpMethod method, string path, HttpContent? content, CancellationToken ct)
   {
      using var request = new HttpRequestMessage(method, new Uri(new Uri(connection.Endpoint.TrimEnd('/') + "/"), path)) { Content = content };
      if (connection.ApiKey.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.ApiKey);

      // The host comes from an address a person typed: it goes to the log as one line, whatever it holds.
      var host = connection.Host.Replace("\n", string.Empty).Replace("\r", string.Empty);
      try
      {
         using var response = await http.SendAsync(request, ct);
         if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<T>(Wire, ct);

         logger.LogWarning("The assistant at {Host} answered {Status} to {Path}.", host, (int)response.StatusCode, path);
         throw new AssistantException(response.StatusCode switch
         {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AssistantFailure.Unauthorized,
            HttpStatusCode.BadRequest when await BlamesTheKeyAsync(response, ct) => AssistantFailure.Unauthorized,
            HttpStatusCode.NotFound => AssistantFailure.UnknownModel,
            HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired => AssistantFailure.RateLimited,
            >= HttpStatusCode.InternalServerError => AssistantFailure.Unreachable,
            _ => AssistantFailure.Unreadable
         });
      }
      catch (Exception error) when (error is HttpRequestException || (error is OperationCanceledException && !ct.IsCancellationRequested))
      {
         logger.LogWarning("The assistant at {Host} could not be reached: {Reason}.", host, error.GetType().Name);
         throw new AssistantException(AssistantFailure.Unreachable, error);
      }
      catch (Exception error) when (error is JsonException or NotSupportedException)
      {
         logger.LogWarning("The assistant at {Host} answered something that is not JSON.", host);
         throw new AssistantException(AssistantFailure.Unreadable, error);
      }
   }

   /// <summary>Reads the start of a refusal only to tell what was refused; none of it is kept, logged or passed on.</summary>
   private static async Task<bool> BlamesTheKeyAsync(HttpResponseMessage response, CancellationToken ct)
   {
      await using var stream = await response.Content.ReadAsStreamAsync(ct);
      var buffer = new byte[MaxRefusalBytes];
      var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
      var start = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
      return KeyWords.Any(word => start.Contains(word, StringComparison.OrdinalIgnoreCase));
   }

   private sealed record ChatRequest(
      string Model, IReadOnlyList<ChatMessage> Messages,
      [property: JsonPropertyName("response_format")] ResponseFormat ResponseFormat);

   private sealed record ChatMessage(string Role, string? Content);

   private sealed record ResponseFormat(string Type);

   private sealed record ChatResponse(IReadOnlyList<ChatChoice>? Choices);

   private sealed record ChatChoice(ChatMessage? Message);

   private sealed record ModelList(IReadOnlyList<ModelEntry>? Data);

   private sealed record ModelEntry(string? Id);
}
