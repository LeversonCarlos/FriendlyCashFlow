using CashFlow.Domain.Assistant;
using CashFlow.Domain.Auditing;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Insights;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CashFlow.Infrastructure.Persistence;

// Tables introduced by v8. They are additive: the previous versions do not know them and are not
// affected by them. Keys that point to legacy rows use the legacy types (varchar(128), bigint).

internal sealed class WorkspaceMap : IEntityTypeConfiguration<Workspace>
{
   public void Configure(EntityTypeBuilder<Workspace> builder)
   {
      builder.ToTable("v8_Workspaces");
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
      builder.ToTable("v8_WorkspaceMembers");
      builder.HasKey(x => new { x.ResourceID, x.UserID });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.UserID).KeyColumn();
      builder.HasIndex(x => x.UserID);
   }
}

internal sealed class UserCredentialMap : IEntityTypeConfiguration<UserCredential>
{
   public void Configure(EntityTypeBuilder<UserCredential> builder)
   {
      builder.ToTable("v8_UserCredentials");
      builder.HasKey(x => x.UserID);
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.PasswordHash).HasMaxLength(256).IsUnicode(false).IsRequired();
   }
}

internal sealed class RefreshTokenMap : IEntityTypeConfiguration<RefreshToken>
{
   public void Configure(EntityTypeBuilder<RefreshToken> builder)
   {
      builder.ToTable("v8_RefreshTokens");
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
      builder.ToTable("v8_ApiTokens");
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
      builder.ToTable("v8_CategoryBudgets");
      builder.HasKey(x => new { x.ResourceID, x.CategoryID });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Value).HasColumnType(LegacyColumns.Money);
   }
}

internal sealed class AssistantSettingMap : IEntityTypeConfiguration<AssistantSetting>
{
   public void Configure(EntityTypeBuilder<AssistantSetting> builder)
   {
      builder.ToTable("v8_AssistantSettings");
      builder.HasKey(x => x.ResourceID);
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Provider).HasMaxLength(30).IsUnicode(false).IsRequired();
      builder.Property(x => x.Endpoint).HasMaxLength(AssistantSetting.MaxEndpointLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.Model).HasMaxLength(AssistantSetting.MaxModelLength).IsUnicode(false).IsRequired();
      // Encrypted and encoded: longer than the key it holds.
      builder.Property(x => x.KeyCipher).HasMaxLength(2000).IsUnicode(false).IsRequired();
      builder.Property(x => x.KeyHint).HasMaxLength(8).IsUnicode(false).IsRequired();
   }
}

internal sealed class AuditLogMap : IEntityTypeConfiguration<AuditLog>
{
   public void Configure(EntityTypeBuilder<AuditLog> builder)
   {
      builder.ToTable("v8_AuditLog");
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
      builder.ToTable("v8_AuditChanges");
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
      builder.ToTable("v8_StatementAliases");
      builder.HasKey(x => x.StatementAliasID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Key).HasMaxLength(StatementAlias.KeyMaxLength).IsUnicode(false).IsRequired();
      builder.Property(x => x.Text).HasMaxLength(500).IsUnicode(false).IsRequired();
      builder.HasIndex(x => new { x.ResourceID, x.Type, x.Key }).IsUnique();
   }
}

internal sealed class IndexRateMap : IEntityTypeConfiguration<IndexRate>
{
   public void Configure(EntityTypeBuilder<IndexRate> builder)
   {
      builder.ToTable("v8_IndexRates");
      builder.HasKey(x => new { x.IndexCode, x.Year, x.Month });
      builder.Property(x => x.IndexCode).HasMaxLength(10).IsUnicode(false);
      builder.Property(x => x.Rate).HasColumnType("decimal(9,4)");
   }
}
