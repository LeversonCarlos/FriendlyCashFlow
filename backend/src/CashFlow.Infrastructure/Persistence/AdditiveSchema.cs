using CashFlow.Domain.Assistant;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CashFlow.Infrastructure.Persistence;

// Keys that point to version 6 tables use its types (varchar(128), bigint).

internal sealed class WorkspaceMap : IEntityTypeConfiguration<Workspace>
{
   public void Configure(EntityTypeBuilder<Workspace> builder)
   {
      builder.ToTable("Workspaces");
      builder.HasKey(x => x.ResourceID);
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Name).HasMaxLength(Workspace.NameMaxLength).IsRequired();
      builder.Property(x => x.Currency).HasMaxLength(3).IsUnicode(false).IsRequired();
   }
}

internal sealed class WorkspaceMemberMap : IEntityTypeConfiguration<WorkspaceMember>
{
   public void Configure(EntityTypeBuilder<WorkspaceMember> builder)
   {
      builder.ToTable("WorkspaceMembers");
      builder.HasKey(x => new { x.ResourceID, x.UserID });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.UserID).KeyColumn();
      builder.HasIndex(x => x.UserID);
   }
}

internal sealed class WorkspaceInviteMap : IEntityTypeConfiguration<WorkspaceInvite>
{
   public void Configure(EntityTypeBuilder<WorkspaceInvite> builder)
   {
      builder.ToTable("WorkspaceInvites");
      builder.HasKey(x => x.WorkspaceInviteID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Name).HasMaxLength(WorkspaceInvite.NameMaxLength).IsRequired();
      builder.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false).IsRequired();
      builder.Property(x => x.TokenCipher).HasMaxLength(200).IsUnicode(false).IsRequired();
      builder.Property(x => x.CreatedBy).KeyColumn().IsRequired();
      builder.Ignore(x => x.Level);
      builder.HasIndex(x => x.TokenHash).IsUnique();
      builder.HasIndex(x => x.ResourceID);
   }
}

internal sealed class UserCredentialMap : IEntityTypeConfiguration<UserCredential>
{
   public void Configure(EntityTypeBuilder<UserCredential> builder)
   {
      builder.ToTable("UserCredentials");
      builder.HasKey(x => x.UserID);
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.PasswordHash).HasMaxLength(256).IsUnicode(false).IsRequired();
   }
}

internal sealed class RefreshTokenMap : IEntityTypeConfiguration<RefreshToken>
{
   public void Configure(EntityTypeBuilder<RefreshToken> builder)
   {
      builder.ToTable("RefreshTokens");
      builder.HasKey(x => x.RefreshTokenID);
      builder.Property(x => x.UserID).KeyColumn().IsRequired();
      builder.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false).IsRequired();
      builder.Property(x => x.FamilyID).HasMaxLength(32).IsUnicode(false).IsRequired();
      builder.HasIndex(x => x.TokenHash).IsUnique();
      builder.HasIndex(x => x.FamilyID);
      builder.HasIndex(x => x.UserID);
   }
}

internal sealed class ApiTokenMap : IEntityTypeConfiguration<ApiToken>
{
   public void Configure(EntityTypeBuilder<ApiToken> builder)
   {
      builder.ToTable("ApiTokens");
      builder.HasKey(x => x.ApiTokenID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.UserID).KeyColumn().IsRequired();
      builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
      builder.Property(x => x.Prefix).HasMaxLength(16).IsUnicode(false).IsRequired();
      builder.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false).IsRequired();
      builder.Property(x => x.Scopes).HasMaxLength(50).IsUnicode(false).IsRequired();
      builder.HasIndex(x => x.TokenHash).IsUnique();
      builder.HasIndex(x => new { x.ResourceID, x.UserID });
   }
}

internal sealed class CategoryBudgetMap : IEntityTypeConfiguration<CategoryBudget>
{
   public void Configure(EntityTypeBuilder<CategoryBudget> builder)
   {
      builder.ToTable("CategoryBudgets");
      builder.HasKey(x => new { x.ResourceID, x.CategoryID });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Value).HasColumnType(LegacyColumns.Money);
   }
}

internal sealed class AssistantSettingMap : IEntityTypeConfiguration<AssistantSetting>
{
   public void Configure(EntityTypeBuilder<AssistantSetting> builder)
   {
      builder.ToTable("AssistantSettings");
      builder.HasKey(x => x.ResourceID);
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Provider).HasMaxLength(30).IsUnicode(false).IsRequired();
      builder.Property(x => x.Endpoint).HasMaxLength(AssistantSetting.MaxEndpointLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.Model).HasMaxLength(AssistantSetting.MaxModelLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.KeyCipher).HasMaxLength(2000).IsUnicode(false).IsRequired();
      builder.Property(x => x.KeyHint).HasMaxLength(8).IsUnicode(false).IsRequired();
   }
}

internal sealed class AuditLogMap : IEntityTypeConfiguration<AuditLog>
{
   public void Configure(EntityTypeBuilder<AuditLog> builder)
   {
      builder.ToTable("AuditLog");
      builder.HasKey(x => x.AuditLogID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.ActorID).KeyColumn().IsRequired();
      builder.Property(x => x.ActorName).HasMaxLength(500).IsRequired();
      builder.Property(x => x.Action).HasMaxLength(50).IsUnicode(false).IsRequired();
      builder.Property(x => x.EntityID).HasMaxLength(128).IsUnicode(false);
      builder.Property(x => x.Summary).HasMaxLength(AuditLog.SummaryMaxLength);
      builder.Property(x => x.OperationID).HasMaxLength(AuditLog.OperationIdMaxLength).IsUnicode(false).IsRequired().HasDefaultValue(string.Empty);
      builder.Property(x => x.OperationNote).HasMaxLength(AuditLog.OperationNoteMaxLength);
      builder.Property(x => x.ChangeCount).HasDefaultValue(0);
      builder.Property(x => x.UndoneCount).HasDefaultValue(0);
      builder.Property(x => x.UndoneByOperationID).HasMaxLength(AuditLog.OperationIdMaxLength).IsUnicode(false);
      builder.Ignore(x => x.CanBeUndone);
      builder.HasIndex(x => new { x.ResourceID, x.AuditLogID });
      builder.HasIndex(x => new { x.ResourceID, x.OperationID });
      builder.HasIndex(x => new { x.ResourceID, x.At });
   }
}

internal sealed class AuditChangeMap : IEntityTypeConfiguration<AuditChange>
{
   public void Configure(EntityTypeBuilder<AuditChange> builder)
   {
      builder.ToTable("AuditChanges");
      builder.HasKey(x => x.AuditChangeID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.EntityType).HasMaxLength(20).IsUnicode(false).IsRequired();
      builder.Property(x => x.UndoneByOperationID).HasMaxLength(AuditLog.OperationIdMaxLength).IsUnicode(false);
      builder.Ignore(x => x.IsCreation);
      builder.Ignore(x => x.IsRemoval);
      builder.HasOne<AuditLog>().WithMany().HasForeignKey(x => x.AuditLogID).OnDelete(DeleteBehavior.Cascade);
      builder.HasIndex(x => new { x.ResourceID, x.EntityType, x.EntityID });
   }
}

internal sealed class StatementAliasMap : IEntityTypeConfiguration<StatementAlias>
{
   public void Configure(EntityTypeBuilder<StatementAlias> builder)
   {
      builder.ToTable("StatementAliases");
      builder.HasKey(x => x.StatementAliasID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Key).HasMaxLength(StatementAlias.KeyMaxLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.Text).HasMaxLength(500).IsUnicode(false).IsRequired();
      builder.Property(x => x.LowestValue).HasColumnType(LegacyColumns.Money);
      builder.Property(x => x.HighestValue).HasColumnType(LegacyColumns.Money);
      builder.HasIndex(x => new { x.ResourceID, x.Type, x.Key });
   }
}

internal sealed class StatementCardMap : IEntityTypeConfiguration<StatementCard>
{
   public void Configure(EntityTypeBuilder<StatementCard> builder)
   {
      builder.ToTable("StatementCards");
      builder.HasKey(x => new { x.ResourceID, x.Ending });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Ending).HasMaxLength(StatementCard.EndingLength).IsUnicode(false);
   }
}

internal sealed class StatementRuleMap : IEntityTypeConfiguration<StatementRule>
{
   public void Configure(EntityTypeBuilder<StatementRule> builder)
   {
      builder.ToTable("StatementRules");
      builder.HasKey(x => x.StatementRuleID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Key).HasMaxLength(StatementAlias.KeyMaxLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.Text).HasMaxLength(500).IsUnicode(false).IsRequired();
      builder.Property(x => x.MinValue).HasColumnType(LegacyColumns.Money);
      builder.Property(x => x.MaxValue).HasColumnType(LegacyColumns.Money);
      builder.HasIndex(x => new { x.ResourceID, x.Type, x.Key });
   }
}

