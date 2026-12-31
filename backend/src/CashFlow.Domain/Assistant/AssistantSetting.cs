using CashFlow.Domain.Common;

namespace CashFlow.Domain.Assistant;

public class AssistantSetting : ITenantOwned
{
   public const int MaxModelLength = 120;
   public const int MaxEndpointLength = 300;

   private AssistantSetting() { }

   public string ResourceID { get; private set; } = default!;
   public string Provider { get; private set; } = default!;
   public string Endpoint { get; private set; } = default!;
   public string Model { get; private set; } = default!;

   public string KeyCipher { get; private set; } = "";

   public string KeyHint { get; private set; } = "";

   public DateTime? KeyRegisteredAt { get; private set; }

   public DateTime UpdatedAt { get; private set; }

   public static AssistantSetting For(string resourceId) => new() { ResourceID = resourceId };

   public void Use(string provider, string endpoint, string model, DateTime now)
   {
      if (model.Length > MaxModelLength) throw new DomainException("O nome do modelo é longo demais.") { Field = "model" };
      if (endpoint.Length > MaxEndpointLength) throw new DomainException("O endereço do provedor é longo demais.") { Field = "endpoint" };
      (Provider, Endpoint, Model, UpdatedAt) = (provider, endpoint, model, now);
   }

   public void RegisterKey(string cipher, string hint, DateTime now) =>
      (KeyCipher, KeyHint, KeyRegisteredAt) = (cipher, hint, cipher.Length > 0 ? now : null);
}
