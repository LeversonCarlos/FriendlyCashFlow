using CashFlow.Domain;

namespace CashFlow.Application.Identity;

public sealed record WorkspaceDto(string Id, string Name, WorkspaceRole Role, bool Current, string Currency);

public sealed record MeDto(
   string UserId, string Name, string Email, string Actor, bool CanWrite, WorkspaceDto Workspace, IReadOnlyList<WorkspaceDto> Workspaces);

public sealed record AuthResult(string AccessToken, DateTime ExpiresAt, string RefreshToken, MeDto User);
