using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Assistant;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Common;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;
using LedgerEntry = CashFlow.Domain.Ledger.Entry;

namespace CashFlow.Infrastructure.Persistence;

/// <summary>
/// One context over two generations of tables: the frozen <c>v6_*</c> schema shared with the previous
/// versions and the tables added beside them. Multitenancy is enforced here, not in the use cases:
/// tenant-owned sets are filtered by the current workspace on read and guarded on write.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser user, LedgerChanges ledger, ChangeJournal journal)
   : DbContext(options), IAppDbContext
{
   public const string MigrationsHistoryTable = "__EFMigrationsHistory";

   // Read by the query filters; evaluated on every query, so one context can serve a request that changes workspace.
   private string TenantId => user.ResourceId;

   public DbSet<User> Users => Set<User>();
   public DbSet<UserResource> UserResources => Set<UserResource>();
   public DbSet<UserRole> UserRoles => Set<UserRole>();
   public DbSet<Workspace> Workspaces => Set<Workspace>();
   public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
   public DbSet<UserCredential> UserCredentials => Set<UserCredential>();
   public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
   public DbSet<ApiToken> ApiTokens => Set<ApiToken>();

   public DbSet<Account> Accounts => Set<Account>();
   public DbSet<Category> Categories => Set<Category>();
   public DbSet<Pattern> Patterns => Set<Pattern>();
   public DbSet<Recurrency> Recurrencies => Set<Recurrency>();
   public DbSet<Entry> Entries => Set<Entry>();
   public DbSet<Balance> Balances => Set<Balance>();
   public DbSet<LegacyBudget> LegacyBudgets => Set<LegacyBudget>();
   public DbSet<CategoryBudget> CategoryBudgets => Set<CategoryBudget>();
   public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
   public DbSet<AuditChange> AuditChanges => Set<AuditChange>();
   public DbSet<StatementAlias> StatementAliases => Set<StatementAlias>();
   public DbSet<StatementRule> StatementRules => Set<StatementRule>();
   public DbSet<StatementCard> StatementCards => Set<StatementCard>();
   public DbSet<AssistantSetting> AssistantSettings => Set<AssistantSetting>();

   protected override void OnModelCreating(ModelBuilder modelBuilder)
   {
      modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

      OwnedByTenant<Account>(modelBuilder);
      OwnedByTenant<Category>(modelBuilder);
      OwnedByTenant<Pattern>(modelBuilder);
      OwnedByTenant<Recurrency>(modelBuilder);
      OwnedByTenant<Entry>(modelBuilder);
      OwnedByTenant<Balance>(modelBuilder);
      OwnedByTenant<LegacyBudget>(modelBuilder);
      modelBuilder.Entity<CategoryBudget>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<AuditLog>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<AuditChange>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<StatementAlias>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<StatementRule>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<StatementCard>().HasQueryFilter(x => x.ResourceID == TenantId);
      modelBuilder.Entity<AssistantSetting>().HasQueryFilter(x => x.ResourceID == TenantId);
   }

   private void OwnedByTenant<T>(ModelBuilder modelBuilder) where T : LegacyEntity, ITenantOwned =>
      modelBuilder.Entity<T>().HasQueryFilter(x => x.ResourceID == TenantId && x.RowStatus == (short)RowStatus.Active);

   public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
   {
      GuardTenant();
      if (!ledger.Paused) NoticeLedgerChanges();
      NoticeRevertibleChanges();
      var written = await base.SaveChangesAsync(cancellationToken);
      journal.Saved();
      return written;
   }

   public override int SaveChanges() => throw new NotSupportedException("Use SaveChangesAsync.");

   /// <summary>Last line of defence of the tenant isolation: nothing is written outside the current workspace.</summary>
   private void GuardTenant()
   {
      foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
      {
         if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
         if (!user.IsAuthenticated || entry.Entity.ResourceID != user.ResourceId)
            throw new InvalidOperationException($"Attempt to write a {entry.Metadata.ClrType.Name} outside the current workspace.");
      }
   }

   /// <summary>Hands the audit trail the records being written, with their state in the database, so the change can be reverted later.</summary>
   private void NoticeRevertibleChanges()
   {
      foreach (var entry in ChangeTracker.Entries())
      {
         if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) || !ChangeJournal.Follows(entry.Entity)) continue;
         journal.Notice(entry.Entity, entry.State == EntityState.Added ? null : () => entry.OriginalValues.ToObject(), entry.State == EntityState.Deleted);
      }
   }

   /// <summary>Tells the ledger which balances, pattern counters and series became stale with this save.</summary>
   private void NoticeLedgerChanges()
   {
      foreach (var entry in ChangeTracker.Entries<Entry>())
      {
         if (entry.State is EntityState.Modified or EntityState.Deleted)
         {
            var original = entry.OriginalValues;
            ledger.Stale(
               original.GetValue<long?>(nameof(LedgerEntry.AccountID)), original.GetValue<DateTime>(nameof(LedgerEntry.SearchDate)),
               original.GetValue<long?>(nameof(LedgerEntry.PatternID)), original.GetValue<long?>(nameof(LedgerEntry.RecurrencyID)));
         }
         if (entry.State is EntityState.Added or EntityState.Modified)
         {
            var current = entry.Entity;
            ledger.Stale(current.AccountID, current.SearchDate, current.PatternID, current.RecurrencyID);
         }
         if (entry.State is EntityState.Added) ledger.Inserted(entry.Entity);
      }
   }
}
