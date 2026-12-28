using System.Net;
using System.Text;
using System.Text.Json;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Assistant;
using CashFlow.Infrastructure.Assistant;
using CashFlow.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CashFlow.UnitTests.Infrastructure;

/// <summary>The client of a language model against a service that is never real: what is asked, and what is made of each answer.</summary>
public class ChatModelClientTests
{
   private static readonly AssistantConnection Connection = new("https://ia.example.com/v1", "modelo-de-teste", "chave-de-teste");

   private sealed class Service(HttpStatusCode status, string body) : HttpMessageHandler
   {
      public HttpRequestMessage? Request { get; private set; }
      public string? Sent { get; private set; }

      protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
      {
         Request = request;
         Sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
         return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
      }
   }

   private static (ChatModelClient Client, Service Service) Client(string answer, HttpStatusCode status = HttpStatusCode.OK)
   {
      var service = new Service(status, answer);
      return (new ChatModelClient(new HttpClient(service), NullLogger<ChatModelClient>.Instance), service);
   }

   /// <summary>The envelope of a chat completion around what the model wrote.</summary>
   private static string Completion(string content) =>
      JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } });

   [Fact]
   public async Task The_request_carries_the_instructions_the_content_and_nothing_about_who_asks()
   {
      var (client, service) = Client(Completion("""{"lines":[]}"""));

      Assert.Equal("""{"lines":[]}""", await client.AskAsync(Connection, "Leia a fatura.", "03/04 PADARIA ESTRELA 23,90", CancellationToken.None));

      Assert.Equal((HttpMethod.Post, "https://ia.example.com/v1/chat/completions"), (service.Request!.Method, service.Request.RequestUri!.ToString()));
      Assert.Equal(("Bearer", "chave-de-teste"), (service.Request.Headers.Authorization!.Scheme, service.Request.Headers.Authorization.Parameter));
      Assert.False(service.Request.Headers.Contains("Cookie"));

      using var sent = JsonDocument.Parse(service.Sent!);
      var root = sent.RootElement;
      // Only what the protocol needs; no temperature, which some models refuse.
      Assert.Equal(["model", "messages", "response_format"], root.EnumerateObject().Select(x => x.Name));
      Assert.Equal(("modelo-de-teste", "json_object"), (root.GetProperty("model").GetString(), root.GetProperty("response_format").GetProperty("type").GetString()));
      Assert.Equal(
         [("system", "Leia a fatura."), ("user", "03/04 PADARIA ESTRELA 23,90")],
         root.GetProperty("messages").EnumerateArray().Select(x => (x.GetProperty("role").GetString()!, x.GetProperty("content").GetString()!)));
   }

   [Theory]
   [InlineData("https://ia.example.com/v1/", "https://ia.example.com/v1/chat/completions")]
   [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1/chat/completions")]
   public async Task The_endpoint_is_a_base_address_and_a_local_model_needs_no_key(string endpoint, string expected)
   {
      var (client, service) = Client(Completion("{}"));

      await client.AskAsync(new AssistantConnection(endpoint, "m", ""), "i", "c", CancellationToken.None);

      Assert.Equal(expected, service.Request!.RequestUri!.ToString());
      Assert.Null(service.Request.Headers.Authorization);
   }

   [Theory]
   [InlineData(HttpStatusCode.Unauthorized, """{"error":{"message":"invalid key"}}""", AssistantFailure.Unauthorized)]
   [InlineData(HttpStatusCode.Forbidden, "", AssistantFailure.Unauthorized)]
   [InlineData(HttpStatusCode.NotFound, """{"error":"model not found"}""", AssistantFailure.UnknownModel)]
   [InlineData(HttpStatusCode.TooManyRequests, "slow down", AssistantFailure.RateLimited)]
   [InlineData(HttpStatusCode.PaymentRequired, "", AssistantFailure.RateLimited)]
   [InlineData(HttpStatusCode.BadGateway, "<html>gateway</html>", AssistantFailure.Unreachable)]
   [InlineData(HttpStatusCode.BadRequest, """{"error":"bad"}""", AssistantFailure.Unreadable)]
   // Gemini answers a bad key with 400 where the others answer 401: the words are what tell it apart.
   [InlineData(HttpStatusCode.BadRequest, """[{"error":{"code":400,"message":"API key not valid. Please pass a valid API key.","status":"INVALID_ARGUMENT"}}]""", AssistantFailure.Unauthorized)]
   [InlineData(HttpStatusCode.OK, "<html>gateway</html>", AssistantFailure.Unreadable)]
   [InlineData(HttpStatusCode.OK, """{"choices":[]}""", AssistantFailure.Unreadable)]
   [InlineData(HttpStatusCode.OK, """{"choices":[{"message":{"role":"assistant","content":""}}]}""", AssistantFailure.Unreadable)]
   public async Task A_service_that_does_not_answer_properly_fails_with_a_reason_a_person_can_act_on(HttpStatusCode status, string body, AssistantFailure expected)
   {
      var (client, _) = Client(body, status);

      var error = await Assert.ThrowsAsync<AssistantException>(() => client.AskAsync(Connection, "i", "c", CancellationToken.None));

      Assert.Equal(expected, error.Failure);
      // What the service wrote may echo what was sent: none of it travels in the error.
      Assert.DoesNotContain("invalid key", error.ToString());
   }

   [Fact]
   public async Task A_service_that_cannot_be_reached_or_takes_too_long_is_unreachable()
   {
      var down = new ChatModelClient(new HttpClient(new Down(new HttpRequestException("refused"))), NullLogger<ChatModelClient>.Instance);
      var slow = new ChatModelClient(new HttpClient(new Down(new TaskCanceledException("timeout"))), NullLogger<ChatModelClient>.Instance);

      Assert.Equal(AssistantFailure.Unreachable, (await Assert.ThrowsAsync<AssistantException>(() => down.AskAsync(Connection, "i", "c", CancellationToken.None))).Failure);
      Assert.Equal(AssistantFailure.Unreachable, (await Assert.ThrowsAsync<AssistantException>(() => slow.ModelsAsync(Connection, CancellationToken.None))).Failure);
   }

   private sealed class Down(Exception error) : HttpMessageHandler
   {
      protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw error;
   }

   [Fact]
   public async Task The_models_a_key_opens_come_by_name_in_order_and_once()
   {
      var (client, service) = Client("""
         {"object":"list","data":[
            {"id":"models/gemini-pequeno","object":"model"},
            {"id":"alfa"},{"id":"alfa"},{"id":"  "},{"object":"model"},
            {"id":"beta-2"}
         ]}
         """);

      Assert.Equal(["alfa", "beta-2", "gemini-pequeno"], await client.ModelsAsync(Connection, CancellationToken.None));
      Assert.Equal((HttpMethod.Get, "https://ia.example.com/v1/models"), (service.Request!.Method, service.Request.RequestUri!.ToString()));
      Assert.Equal("chave-de-teste", service.Request.Headers.Authorization!.Parameter);
      Assert.Null(service.Sent);
   }

   [Theory]
   [InlineData(HttpStatusCode.OK, """{"data":[]}""", AssistantFailure.Unreadable)]
   [InlineData(HttpStatusCode.Unauthorized, "", AssistantFailure.Unauthorized)]
   [InlineData(HttpStatusCode.BadRequest, """{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}""", AssistantFailure.Unauthorized)]
   public async Task A_key_that_opens_nothing_is_a_failure(HttpStatusCode status, string body, AssistantFailure expected)
   {
      var (client, _) = Client(body, status);

      Assert.Equal(expected, (await Assert.ThrowsAsync<AssistantException>(() => client.ModelsAsync(Connection, CancellationToken.None))).Failure);
   }

   [Fact]
   public void A_connection_never_prints_its_key() => Assert.Equal("modelo-de-teste @ ia.example.com", Connection.ToString());
}

public class SecretFileTests
{
   [Fact]
   public void The_first_start_makes_a_secret_and_every_other_start_reads_the_same()
   {
      var folder = Path.Combine(Path.GetTempPath(), "fcf-tests-" + Guid.NewGuid().ToString("N"));
      var path = Path.Combine(folder, "keys", "session.key");
      try
      {
         var first = SecretFile.ReadOrCreate(path);
         var second = SecretFile.ReadOrCreate(path);

         Assert.True(first.Length >= 32);
         Assert.Equal(first, second);
         Assert.NotEqual(first, SecretFile.ReadOrCreate(Path.Combine(folder, "another.key")));
      }
      finally
      {
         Directory.Delete(folder, recursive: true);
      }
   }
}

public class AesSecretProtectorTests
{
   private static AesSecretProtector Protector(string secret = "a-secret-of-the-installation-0123456789") =>
      new(Options.Create(new AuthOptions { JwtSecret = secret }));

   [Fact]
   public void What_is_protected_comes_back_and_does_not_show_in_between()
   {
      var protector = Protector();

      var cipher = protector.Protect("sk-chave-de-teste-0123456789");

      Assert.DoesNotContain("chave", cipher);
      Assert.DoesNotContain("chave", Encoding.Latin1.GetString(Convert.FromBase64String(cipher)));
      Assert.Equal("sk-chave-de-teste-0123456789", protector.Unprotect(cipher));
      // The same secret never looks the same twice.
      Assert.NotEqual(cipher, protector.Protect("sk-chave-de-teste-0123456789"));
      Assert.Equal("", protector.Unprotect(protector.Protect("")));
   }

   [Fact]
   public void Another_installation_secret_or_a_touched_value_reads_nothing()
   {
      var cipher = Protector().Protect("sk-chave-de-teste-0123456789");
      var touched = Convert.FromBase64String(cipher);
      touched[^1] ^= 1;

      Assert.Null(Protector("another-secret-of-another-installation-0123").Unprotect(cipher));
      Assert.Null(Protector().Unprotect(Convert.ToBase64String(touched)));
      Assert.Null(Protector().Unprotect("not base64 at all"));
      Assert.Null(Protector().Unprotect(""));
      Assert.Null(Protector().Unprotect(Convert.ToBase64String([2, 0, 0])));
   }
}
