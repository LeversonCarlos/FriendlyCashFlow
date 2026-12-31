using CashFlow.Domain.Assistant;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Statements;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CashFlow.Application.Abstractions;

/// <summary>
/// Persistence port. Sets of tenant-owned entities are already restricted to the current
/// workspace and to active rows; identity sets are not, and handlers filter them explicitly.
/// </summary>
public interface IAppDbContext
{
   DbSet<User> Users { get; }
   DbSet<UserResource> UserResources { get; }
   DbSet<UserRole> UserRoles { get; }
   DbSet<Workspace> Workspaces { get; }
   DbSet<WorkspaceMember> WorkspaceMembers { get; }
   DbSet<UserCredential> UserCredentials { get; }
   DbSet<RefreshToken> RefreshTokens { get; }
   DbSet<ApiToken> ApiTokens { get; }

   DbSet<Account> Accounts { get; }
   DbSet<Category> Categories { get; }
   DbSet<Pattern> Patterns { get; }
   DbSet<Recurrency> Recurrencies { get; }
   DbSet<Entry> Entries { get; }
   DbSet<Balance> Balances { get; }
   DbSet<LegacyBudget> LegacyBudgets { get; }
   DbSet<CategoryBudget> CategoryBudgets { get; }
   DbSet<AuditLog> AuditLogs { get; }
   DbSet<AuditChange> AuditChanges { get; }
   DbSet<StatementAlias> StatementAliases { get; }
   DbSet<StatementRule> StatementRules { get; }
   DbSet<StatementCard> StatementCards { get; }
   DbSet<AssistantSetting> AssistantSettings { get; }

   DatabaseFacade Database { get; }
   Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
