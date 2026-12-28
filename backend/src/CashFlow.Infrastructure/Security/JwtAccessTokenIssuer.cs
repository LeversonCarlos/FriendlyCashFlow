using System.Security.Claims;
using System.Text;
using CashFlow.Application.Abstractions;
using CashFlow.Domain;
using CashFlow.Domain.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CashFlow.Infrastructure.Security;

/// <summary>Names of the claims carried by a session token.</summary>
public static class SessionClaims
{
   public const string UserId = JwtRegisteredClaimNames.Sub;
   public const string UserName = JwtRegisteredClaimNames.Name;

   /// <summary>The workspace the session works on.</summary>
   public const string Workspace = "ws";

   /// <summary>Informative only: the API reads the role from the database on every request.</summary>
   public const string Role = "role";
}

internal sealed class JwtAccessTokenIssuer(IOptions<AuthOptions> options, TimeProvider clock) : IAccessTokenIssuer
{
   private readonly JsonWebTokenHandler _handler = new();

   public AccessToken Issue(User user, string resourceId, WorkspaceRole role)
   {
      var settings = options.Value;
      var now = clock.GetUtcNow().UtcDateTime;
      var expires = now.AddMinutes(settings.AccessTokenMinutes);
      var token = _handler.CreateToken(new SecurityTokenDescriptor
      {
         Issuer = settings.Issuer,
         Audience = settings.Audience,
         IssuedAt = now,
         NotBefore = now,
         Expires = expires,
         Subject = new ClaimsIdentity(
         [
            new Claim(SessionClaims.UserId, user.UserID),
            new Claim(SessionClaims.UserName, user.Text),
            new Claim(SessionClaims.Workspace, resourceId),
            new Claim(SessionClaims.Role, role.ToString())
         ]),
         SigningCredentials = new SigningCredentials(SigningKey(settings), SecurityAlgorithms.HmacSha256)
      });
      return new AccessToken(token, expires);
   }

   public static SymmetricSecurityKey SigningKey(AuthOptions settings) => new(Encoding.UTF8.GetBytes(settings.JwtSecret));
}
