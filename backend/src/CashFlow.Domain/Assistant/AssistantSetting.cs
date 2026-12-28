using CashFlow.Domain.Common;

namespace CashFlow.Domain.Assistant;

/// <summary>
/// The language model a workspace chose for what the rules of the application do not read by themselves.
/// One row per workspace, in a table of its own.
/// </summary>
public class AssistantSetting : ITenantOwned
{
   public const int MaxModelLength = 120;
   public const int MaxEndpointLength = 300;

   private AssistantSetting() { }

   public string ResourceID { get; private set; } = default!;
   public string Provider { get; private set; } = default!;
   public string Endpoint { get; private set; } = default!;
   public string Model { get; private set; } = default!;

   /// <summary>The key of the provider, encrypted. It never leaves the server in any other form.</summary>
   public string KeyCipher { get; private set; } = "";

   /// <summary>The last characters of the key: enough to tell which one is registered, useless to anyone else.</summary>
   public string KeyHint { get; private set; } = "";

   /// <summary>
   /// When the key was registered. A provider does not say when a key expires, so how old it is
   /// is what there is to go by when it stops working.
   /// </summary>
   public DateTime? KeyRegisteredAt { get; private set; }

   public DateTime UpdatedAt { get; private set; }

   public static AssistantSetting For(string resourceId) => new() { ResourceID = resourceId };

   public void Use(string provider, string endpoint, string model, DateTime now)
   {
      if (model.Length > MaxModelLength) throw new DomainException("O nome do modelo é longo demais.") { Field = "model" };
      if (endpoint.Length > MaxEndpointLength) throw new DomainException("O endereço do provedor é longo demais.") { Field = "endpoint" };
      (Provider, Endpoint, Model, UpdatedAt) = (provider, endpoint, model, now);
   }

   /// <summary>Keeps a key and the day it came. A service that asks for none has no key, and no day to show.</summary>
   public void RegisterKey(string cipher, string hint, DateTime now) =>
      (KeyCipher, KeyHint, KeyRegisteredAt) = (cipher, hint, cipher.Length > 0 ? now : null);
}
