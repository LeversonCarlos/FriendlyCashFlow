using CashFlow.Domain;
using CashFlow.Domain.Common;
using CashFlow.Domain.Identity;

namespace CashFlow.UnitTests.Domain;

public class IdentityTests
{
   private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

   [Theory]
   [InlineData("  Ana@Example.COM ", "ana@example.com")]
   [InlineData("a.b+tag@sub.example.org", "a.b+tag@sub.example.org")]
   public void Emails_are_normalised(string input, string expected) => Assert.Equal(expected, Email.Normalize(input));

   [Theory]
   [InlineData("")]
   [InlineData("ana")]
   [InlineData("ana@example")]
   [InlineData("ana@@example.com")]
   [InlineData("ana @example.com")]
   [InlineData("@example.com")]
   public void Malformed_emails_are_rejected(string input) =>
      Assert.Equal("email", Assert.Throws<DomainException>(() => Email.Normalize(input)).Field);

   [Fact]
   public void Too_many_wrong_passwords_lock_the_user_out_for_a_while()
   {
      var credential = UserCredential.For("u", "hash", Now);
      for (var attempt = 1; attempt < 5; attempt++)
      {
         credential.RegisterFailure(5, TimeSpan.FromMinutes(15), Now);
         Assert.False(credential.IsLockedOut(Now));
      }

      credential.RegisterFailure(5, TimeSpan.FromMinutes(15), Now);
      Assert.True(credential.IsLockedOut(Now.AddMinutes(14)));
      Assert.False(credential.IsLockedOut(Now.AddMinutes(16)));
   }

   [Fact]
   public void A_successful_sign_in_clears_the_failures()
   {
      var credential = UserCredential.For("u", "hash", Now);
      for (var attempt = 0; attempt < 4; attempt++) credential.RegisterFailure(5, TimeSpan.FromMinutes(15), Now);
      credential.RegisterSuccess();
      credential.RegisterFailure(5, TimeSpan.FromMinutes(15), Now);
      Assert.False(credential.IsLockedOut(Now));
   }

   [Fact]
   public void A_read_only_token_acts_as_viewer_and_a_write_token_as_editor_never_as_owner()
   {
      var readOnly = ApiToken.Issue("ws", "u", "painel", "fcf_secret-secret", "hash", canWrite: false, Now, null);
      var readWrite = ApiToken.Issue("ws", "u", "agente", "fcf_secret-secret", "hash", canWrite: true, Now, null);
      Assert.Equal(WorkspaceRole.Viewer, readOnly.RoleCeiling);
      Assert.Equal(WorkspaceRole.Editor, readWrite.RoleCeiling);
   }

   [Fact]
   public void A_token_stops_working_when_it_expires_or_is_revoked()
   {
      var token = ApiToken.Issue("ws", "u", "agente", "fcf_secret-secret", "hash", true, Now, Now.AddDays(1));
      Assert.True(token.IsUsable(Now));
      Assert.False(token.IsUsable(Now.AddDays(2)));

      var revoked = ApiToken.Issue("ws", "u", "agente", "fcf_secret-secret", "hash", true, Now, null);
      revoked.Revoke(Now);
      Assert.False(revoked.IsUsable(Now));
   }

   [Fact]
   public void Only_a_prefix_of_the_token_is_kept_readable() =>
      Assert.Equal("fcf_abcdefgh", ApiToken.Issue("ws", "u", "n", "fcf_abcdefghijklmnopqrstuvwxyz", "hash", false, Now, null).Prefix);

   [Fact]
   public void Token_use_is_recorded_at_most_every_few_minutes()
   {
      var token = ApiToken.Issue("ws", "u", "n", "fcf_secret-secret", "hash", false, Now, null);
      Assert.True(token.Touch(Now));
      Assert.False(token.Touch(Now.AddMinutes(1)));
      Assert.True(token.Touch(Now.AddMinutes(6)));
   }

   [Fact]
   public void The_legacy_role_rows_include_every_level_up_to_the_granted_one() =>
      Assert.Equal(["Viewer", "Editor", "Owner"], UserRole.Grant("u", "ws", WorkspaceRole.Owner).Select(x => x.RoleID));

   [Fact]
   public void A_refresh_token_is_marked_when_rotated()
   {
      var token = RefreshToken.Issue("u", "hash", null, Now, TimeSpan.FromDays(30));
      Assert.False(token.WasRotated);
      Assert.Equal(32, token.FamilyID.Length);
      token.Revoke(Now);
      Assert.True(token.WasRotated);
      Assert.True(token.IsExpired(Now.AddDays(31)));
   }
}
