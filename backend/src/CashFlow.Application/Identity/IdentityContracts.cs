using CashFlow.Domain;

namespace CashFlow.Application.Identity;

/// <param name="Currency">ISO 4217 code of the money the workspace is kept in.</param>
public sealed record WorkspaceDto(string Id, string Name, WorkspaceRole Role, bool Current, string Currency);

/// <param name="Actor"><c>user</c> for a person, <c>apiToken</c> for an integration or AI agent.</param>
/// <param name="CanWrite">Whether the caller may create or change data in the current workspace.</param>
public sealed record MeDto(
   string UserId, string Name, string Email, string Actor, bool CanWrite, WorkspaceDto Workspace, IReadOnlyList<WorkspaceDto> Workspaces);

/// <param name="AccessToken">Short-lived bearer token for the API.</param>
/// <param name="RefreshToken">Single-use token that renews the session; a new one comes with every renewal.</param>
public sealed record AuthResult(string AccessToken, DateTime ExpiresAt, string RefreshToken, MeDto User);
