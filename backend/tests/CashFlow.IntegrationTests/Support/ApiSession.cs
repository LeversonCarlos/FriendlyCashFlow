using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CashFlow.Api.Endpoints;
using CashFlow.Application.Accounts;
using CashFlow.Application.Categories;
using CashFlow.Application.Entries;
using CashFlow.Application.Identity;
using CashFlow.Domain;

namespace CashFlow.IntegrationTests.Support;

/// <summary>What a client of the API does, in the vocabulary of the tests.</summary>
public sealed class ApiSession(HttpClient http)
{
   public const string DefaultPassword = "Segredo#2026";
   private const string Root = "/api/v1/";

   public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
   {
      Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
   };

   public HttpClient Http => http;
   public MeDto User { get; private set; } = default!;
   public string Email => User.Email;

   // ---- session -------------------------------------------------------------------------------

   public async Task RegisterAsync(string name, string email, string password) =>
      Open(await Post<SessionResponse>("auth/register", new RegisterRequest(name, email, password)));

   public async Task LoginAsync(string email, string password) =>
      Open(await Post<SessionResponse>("auth/login", new LoginRequest(email, password)));

   public void Open(SessionResponse session)
   {
      User = session.User;
      UseToken(session.AccessToken);
   }

   public void UseToken(string? token) =>
      http.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);

   public void Speak(string language)
   {
      http.DefaultRequestHeaders.AcceptLanguage.Clear();
      http.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
   }

   /// <summary>Groups the following calls into one round of work (<c>X-Operation-Id</c>); null goes back to one round per call.</summary>
   public void Operation(string? id, string? note = null)
   {
      http.DefaultRequestHeaders.Remove("X-Operation-Id");
      http.DefaultRequestHeaders.Remove("X-Operation-Note");
      if (id is not null) http.DefaultRequestHeaders.TryAddWithoutValidation("X-Operation-Id", id);
      if (note is not null) http.DefaultRequestHeaders.TryAddWithoutValidation("X-Operation-Note", Uri.EscapeDataString(note));
   }

   // ---- raw calls -----------------------------------------------------------------------------

   public Task<HttpResponseMessage> Send(HttpMethod method, string url, object? body = null)
   {
      var request = new HttpRequestMessage(method, Root + url);
      if (body is string text) request.Content = new StringContent(text, Encoding.UTF8, "text/csv");
      else if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: Json);
      return http.SendAsync(request);
   }

   public Task<T> Get<T>(string url) => Read<T>(HttpMethod.Get, url);
   public Task<T> Post<T>(string url, object? body = null) => Read<T>(HttpMethod.Post, url, body);
   public Task<T> Put<T>(string url, object? body = null) => Read<T>(HttpMethod.Put, url, body);

   public async Task Call(HttpMethod method, string url, object? body = null)
   {
      using var response = await Send(method, url, body);
      await EnsureSuccess(response);
   }

   /// <summary>Calls expecting a failure and returns the problem details the API answered with.</summary>
   public async Task<Problem> Fail(HttpStatusCode expected, HttpMethod method, string url, object? body = null)
   {
      using var response = await Send(method, url, body);
      var content = await response.Content.ReadAsStringAsync();
      Assert.True(response.StatusCode == expected, $"Expected {(int)expected} from {method} {url} but got {(int)response.StatusCode}: {content}");
      return content.Length == 0 ? new Problem(null, null, null) : JsonSerializer.Deserialize<Problem>(content, Json)!;
   }

   private async Task<T> Read<T>(HttpMethod method, string url, object? body = null)
   {
      using var response = await Send(method, url, body);
      await EnsureSuccess(response);
      return (await response.Content.ReadFromJsonAsync<T>(Json))!;
   }

   private static async Task EnsureSuccess(HttpResponseMessage response)
   {
      if (response.IsSuccessStatusCode) return;
      Assert.Fail($"{response.RequestMessage!.Method} {response.RequestMessage.RequestUri} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
   }

   // ---- vocabulary ----------------------------------------------------------------------------

   public async Task<AccountDto> Account(string name, AccountType type = AccountType.Bank) =>
      await Post<AccountDto>("accounts", new AccountInput(name, type, DueDay: type == AccountType.CreditCard ? (short)10 : null));

   public async Task<CategoryDto> Category(string name, EntryType type = EntryType.Expense, long? parentId = null) =>
      await Post<CategoryDto>("categories", new CategoryInput(name, type, parentId));

   public Task<EntryDto> Expense(long accountId, decimal value, DateOnly due, string text = "Mercado", long? categoryId = null, bool paid = false, RecurrenceInput? recurrence = null) =>
      Post<EntryDto>("entries", new EntryInput(EntryType.Expense, text, value, due, accountId, categoryId, paid, Recurrence: recurrence));

   public Task<EntryDto> Income(long accountId, decimal value, DateOnly due, string text = "Salário", long? categoryId = null, bool paid = false) =>
      Post<EntryDto>("entries", new EntryInput(EntryType.Income, text, value, due, accountId, categoryId, paid));

   public Task<MonthFlowDto> Month(DateOnly date, long? accountId = null) =>
      Get<MonthFlowDto>($"entries/month?year={date.Year}&month={date.Month}" + (accountId.HasValue ? $"&accountId={accountId}" : string.Empty));

   public async Task<AccountDto> AccountState(long accountId) => (await Get<List<AccountDto>>("accounts")).Single(x => x.Id == accountId);
}

public sealed record Problem(string? Title, string? Code, Dictionary<string, string[]>? Errors);
