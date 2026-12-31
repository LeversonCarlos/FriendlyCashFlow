using System.Security.Cryptography;
using System.Text;
using CashFlow.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace CashFlow.Infrastructure.Security;

/// <summary>pbkdf2-sha256$iterations$salt$key, so the iterations can grow without invalidating old hashes.</summary>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
   private const string Scheme = "pbkdf2-sha256";
   private const int Iterations = 600_000; // OWASP recommendation for PBKDF2-HMAC-SHA256
   private const int SaltSize = 16;
   private const int KeySize = 32;

   public string Hash(string password)
   {
      var salt = RandomNumberGenerator.GetBytes(SaltSize);
      var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
      return $"{Scheme}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
   }

   public bool Verify(string hash, string password)
   {
      var parts = hash.Split('$');
      if (parts.Length != 4 || parts[0] != Scheme || !int.TryParse(parts[1], out var iterations) || iterations is < 1 or > 10_000_000) return false;
      try
      {
         var salt = Convert.FromBase64String(parts[2]);
         var expected = Convert.FromBase64String(parts[3]);
         var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
         return CryptographicOperations.FixedTimeEquals(actual, expected);
      }
      catch (FormatException)
      {
         return false;
      }
   }
}

/// <summary>MD5 of version 6, for the first sign-in of its users and for a rollback.</summary>
internal sealed class LegacyPasswordHasher(IOptions<CompatibilityOptions> options) : ILegacyPasswordHasher
{
   public string Hash(string password)
   {
      var salt = Encoding.ASCII.GetBytes(options.Value.LegacyPasswordSalt);
      var text = Encoding.ASCII.GetBytes(password);
      var mixed = new byte[salt.Length + text.Length];

      // Bytes of salt and password alternate, and the longer one fills the tail.
      for (int s = 0, t = 0, i = 0; i < mixed.Length;)
      {
         if (s < salt.Length) mixed[i++] = salt[s++];
         if (t < text.Length) mixed[i++] = text[t++];
      }
#pragma warning disable CA5351 // MD5 is required for compatibility with the legacy application
      return Convert.ToBase64String(MD5.HashData(mixed));
#pragma warning restore CA5351
   }
}
