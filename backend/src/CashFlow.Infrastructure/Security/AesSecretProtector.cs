using System.Security.Cryptography;
using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Assistant;
using Microsoft.Extensions.Options;

namespace CashFlow.Infrastructure.Security;

internal sealed class AesSecretProtector(IOptions<AuthOptions> options) : ISecretProtector
{
   private const byte Version = 1;
   private const int NonceSize = 12;
   private const int TagSize = 16;
   private static readonly byte[] Purpose = "fcf:stored-secret:v1"u8.ToArray();

   private readonly byte[] _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(options.Value.JwtSecret), 32, info: Purpose);

   public string Protect(string secret)
   {
      var plain = Encoding.UTF8.GetBytes(secret);
      var sealedBytes = new byte[1 + NonceSize + TagSize + plain.Length];
      sealedBytes[0] = Version;
      var nonce = sealedBytes.AsSpan(1, NonceSize);
      RandomNumberGenerator.Fill(nonce);

      using var aes = new AesGcm(_key, TagSize);
      aes.Encrypt(nonce, plain, sealedBytes.AsSpan(1 + NonceSize + TagSize), sealedBytes.AsSpan(1 + NonceSize, TagSize));
      return Convert.ToBase64String(sealedBytes);
   }

   public string? Unprotect(string cipher)
   {
      try
      {
         var sealedBytes = Convert.FromBase64String(cipher);
         if (sealedBytes.Length < 1 + NonceSize + TagSize || sealedBytes[0] != Version) return null;
         var plain = new byte[sealedBytes.Length - 1 - NonceSize - TagSize];

         using var aes = new AesGcm(_key, TagSize);
         aes.Decrypt(sealedBytes.AsSpan(1, NonceSize), sealedBytes.AsSpan(1 + NonceSize + TagSize), sealedBytes.AsSpan(1 + NonceSize, TagSize), plain);
         return Encoding.UTF8.GetString(plain);
      }
      catch (Exception error) when (error is FormatException or CryptographicException)
      {
         return null;
      }
   }
}
