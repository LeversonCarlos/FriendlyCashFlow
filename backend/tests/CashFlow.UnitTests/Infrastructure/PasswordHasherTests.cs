using CashFlow.Application.Abstractions;
using CashFlow.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace CashFlow.UnitTests.Infrastructure;

public class PasswordHasherTests
{
   private readonly Pbkdf2PasswordHasher _hasher = new();

   [Fact]
   public void A_password_verifies_against_its_own_hash_only()
   {
      var hash = _hasher.Hash("correct horse battery staple");
      Assert.True(_hasher.Verify(hash, "correct horse battery staple"));
      Assert.False(_hasher.Verify(hash, "correct horse battery stapl"));
   }

   [Fact]
   public void The_same_password_never_produces_the_same_hash() =>
      Assert.NotEqual(_hasher.Hash("senha-forte-123"), _hasher.Hash("senha-forte-123"));

   [Fact]
   public void The_hash_describes_its_own_parameters() =>
      Assert.StartsWith("pbkdf2-sha256$600000$", _hasher.Hash("senha-forte-123"));

   [Theory]
   [InlineData("")]
   [InlineData("v8")]
   [InlineData("pbkdf2-sha256$x$y$z")]
   [InlineData("pbkdf2-sha256$600000$not-base64$not-base64")]
   [InlineData("UTOVSdZoxCKYSRIjUno6qA==")]
   public void A_malformed_or_foreign_hash_never_verifies(string hash) => Assert.False(_hasher.Verify(hash, "abc123"));

   [Theory]
   // Expected values computed independently from the algorithm of the previous version (Helpers/Crypt.cs).
   [InlineData("MyPasswordSalt", "abc123", "UTOVSdZoxCKYSRIjUno6qA==")]
   [InlineData("MyPasswordSalt", "UmaSenhaBemMaiorQueOSal123", "SFaYvvd9gbQNWE+hbMSRBw==")]
   [InlineData("", "abc", "kAFQmDzST7DWlj99KOF/cg==")]
   public void The_legacy_hash_matches_the_previous_version(string salt, string password, string expected)
   {
      var hasher = new LegacyPasswordHasher(Options.Create(new CompatibilityOptions { LegacyPasswordSalt = salt }));
      Assert.Equal(expected, hasher.Hash(password));
   }
}
