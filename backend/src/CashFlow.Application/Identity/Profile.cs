using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Identity;

/// <summary>Who is calling, on which workspace and with which permissions. Works for sessions and API tokens.</summary>
public sealed record GetMeQuery : IQuery<MeDto>;

[InteractiveOnly]
public sealed record UpdateProfileCommand(string Name) : ICommand<MeDto>;

/// <summary>Changes the password and ends every other session of the user.</summary>
[InteractiveOnly]
public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand<Unit>;

internal sealed class GetMeHandler(CurrentUserAccount account, Sessions sessions) : IRequestHandler<GetMeQuery, MeDto>
{
   public async Task<MeDto> Handle(GetMeQuery request, CancellationToken ct) => await sessions.DescribeAsync(await account.GetAsync(ct), ct);
}

internal sealed class UpdateProfileHandler(CurrentUserAccount account, Sessions sessions) : IRequestHandler<UpdateProfileCommand, MeDto>
{
   public async Task<MeDto> Handle(UpdateProfileCommand request, CancellationToken ct)
   {
      var user = await account.GetAsync(ct);
      user.Rename(request.Name);
      return await sessions.DescribeAsync(user, ct);
   }
}

internal sealed class ChangePasswordValidator(PasswordPolicy policy) : IValidator<ChangePasswordCommand>
{
   public void Validate(ChangePasswordCommand request, ValidationErrors errors) => policy.Check(request.NewPassword, "newPassword", errors);
}

internal sealed class ChangePasswordHandler(
   IAppDbContext db, CurrentUserAccount account, Sessions sessions, PasswordKeeper passwords, IPasswordHasher hasher)
   : IRequestHandler<ChangePasswordCommand, Unit>
{
   public async Task<Unit> Handle(ChangePasswordCommand request, CancellationToken ct)
   {
      var user = await account.GetAsync(ct);
      var credential = await db.UserCredentials.FirstOrDefaultAsync(x => x.UserID == user.UserID, ct);
      if (credential is null || !credential.HasPassword || !hasher.Verify(credential.PasswordHash, request.CurrentPassword ?? string.Empty))
         throw Errors.Validation("currentPassword", "Senha atual incorreta.");

      passwords.Change(user, credential, request.NewPassword);
      await sessions.RevokeAllAsync(user.UserID, ct);
      return Unit.Value;
   }
}

/// <summary>Loads the account of whoever is calling.</summary>
public sealed class CurrentUserAccount(IAppDbContext db, ICurrentUser user)
{
   public async Task<User> GetAsync(CancellationToken ct) =>
      await db.Users.FirstOrDefaultAsync(x => x.UserID == user.UserId, ct) ?? throw Errors.Unauthorized();
}
