using CashFlow.Domain.Common;
using CashFlow.Domain.Identity;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CashFlow.Infrastructure.Persistence;

// Mapping of the tables created by the previous versions. Table, column, type and index names
// reproduce the legacy model exactly: this is the contract that keeps a rollback possible.
// Do not change anything here without also changing the legacy application.

internal static class LegacyColumns
{
   public const string Key = "varchar(128)";
   public const string Text = "varchar(500)";
   public const string Money = "decimal(15,2)";
   public const string Date = "datetime2";

   public static void RowColumns<T>(this EntityTypeBuilder<T> builder) where T : LegacyEntity
   {
      builder.Property(x => x.RowStatus).HasColumnType("smallint");
      builder.Property(x => x.RowDate).HasColumnType(Date);
   }

   public static PropertyBuilder<string> KeyColumn(this PropertyBuilder<string> property) =>
      property.HasColumnType(Key).HasMaxLength(128).IsUnicode(false);

   public static PropertyBuilder<string> TextColumn(this PropertyBuilder<string> property) =>
      property.HasColumnType(Text).HasMaxLength(500).IsUnicode(false).IsRequired();
}

internal sealed class UserMap : IEntityTypeConfiguration<User>
{
   public void Configure(EntityTypeBuilder<User> builder)
   {
      builder.ToTable("v6_identityUsers");
      builder.HasKey(x => x.UserID);
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.UserName).KeyColumn().IsRequired();
      builder.Property(x => x.PasswordHash).TextColumn();
      builder.Property(x => x.Text).TextColumn();
      builder.Property(x => x.SelectedResourceID).HasColumnType(LegacyColumns.Key).HasMaxLength(128).IsUnicode(false);
      builder.Property(x => x.JoinDate).HasColumnType(LegacyColumns.Date);
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.UserID }).HasDatabaseName("v6_identityUsers_index_UserID");
      builder.HasIndex(x => new { x.RowStatus, x.UserName, x.PasswordHash }).HasDatabaseName("v6_identityUsers_index_Login");
   }
}

internal sealed class UserResourceMap : IEntityTypeConfiguration<UserResource>
{
   public void Configure(EntityTypeBuilder<UserResource> builder)
   {
      builder.ToTable("v6_identityUserResources");
      builder.HasKey(x => new { x.UserID, x.ResourceID });
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.UserID, x.ResourceID }).HasDatabaseName("v6_identityUserResources_index_Search");
   }
}

internal sealed class UserRoleMap : IEntityTypeConfiguration<UserRole>
{
   public void Configure(EntityTypeBuilder<UserRole> builder)
   {
      builder.ToTable("v6_identityUserRoles");
      builder.HasKey(x => new { x.UserID, x.RoleID });
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.RoleID).HasColumnType("varchar(15)").HasMaxLength(15).IsUnicode(false);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.UserID, x.ResourceID, x.RoleID }).HasDatabaseName("v6_identityUserRoles_index_Search");
   }
}

internal sealed class LegacyUserTokenMap : IEntityTypeConfiguration<LegacyUserToken>
{
   public void Configure(EntityTypeBuilder<LegacyUserToken> builder)
   {
      builder.ToTable("v6_identityUserTokens");
      builder.HasKey(x => new { x.UserID, x.RefreshToken });
      builder.Property(x => x.UserID).KeyColumn();
      builder.Property(x => x.RefreshToken).KeyColumn();
      builder.Property(x => x.ExpirationDate).HasColumnType(LegacyColumns.Date);
      builder.HasIndex(x => x.RefreshToken).HasDatabaseName("v6_identityUserTokens_index_Search");
   }
}

internal sealed class AccountMap : IEntityTypeConfiguration<Account>
{
   public void Configure(EntityTypeBuilder<Account> builder)
   {
      builder.ToTable("v6_dataAccounts");
      builder.HasKey(x => x.AccountID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Text).TextColumn();
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.AccountID, x.Text }).HasDatabaseName("v6_dataAccounts_index_Search");
   }
}

internal sealed class CategoryMap : IEntityTypeConfiguration<Category>
{
   public void Configure(EntityTypeBuilder<Category> builder)
   {
      builder.ToTable("v6_dataCategories");
      builder.HasKey(x => x.CategoryID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Text).TextColumn();
      builder.Property(x => x.HierarchyText).HasColumnType("varchar(4000)").HasMaxLength(4000).IsUnicode(false).IsRequired();
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.Type, x.CategoryID, x.HierarchyText }).HasDatabaseName("v6_dataCategories_index_Search");
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.Type, x.ParentID, x.CategoryID, x.Text }).HasDatabaseName("v6_dataCategories_index_Parent");
   }
}

internal sealed class PatternMap : IEntityTypeConfiguration<Pattern>
{
   public void Configure(EntityTypeBuilder<Pattern> builder)
   {
      builder.ToTable("v6_dataPatterns");
      builder.HasKey(x => x.PatternID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Text).TextColumn();
      builder.RowColumns();
      builder.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryID).OnDelete(DeleteBehavior.Cascade);
      builder.HasIndex(x => x.CategoryID);
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.Type, x.CategoryID, x.Text }).HasDatabaseName("v6_dataPatterns_index_Search");
   }
}

internal sealed class RecurrencyMap : IEntityTypeConfiguration<Recurrency>
{
   public void Configure(EntityTypeBuilder<Recurrency> builder)
   {
      builder.ToTable("v6_dataRecurrencies");
      builder.HasKey(x => x.RecurrencyID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.EntryValue).HasColumnType(LegacyColumns.Money);
      builder.Property(x => x.EntryDate).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.InitialDate).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.LastDate).HasColumnType(LegacyColumns.Date);
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.RecurrencyID }).HasDatabaseName("v6_dataRecurrencies_index_Search");
   }
}

internal sealed class EntryMap : IEntityTypeConfiguration<Entry>
{
   public void Configure(EntityTypeBuilder<Entry> builder)
   {
      builder.ToTable("v6_dataEntries");
      builder.HasKey(x => x.EntryID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Text).TextColumn();
      builder.Property(x => x.TransferID).HasColumnType(LegacyColumns.Key).HasMaxLength(128).IsUnicode(false);
      builder.Property(x => x.SearchDate).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.DueDate).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.PayDate).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.EntryValue).HasColumnType(LegacyColumns.Money);
      builder.Property(x => x.Sorting).HasColumnType("decimal(20,10)");
      builder.RowColumns();
      builder.HasIndex(x => x.RecurrencyID).HasDatabaseName("v6_dataEntries_index_SearchRecurrency");
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.TransferID }).HasDatabaseName("v6_dataEntries_index_SearchTransfer");
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.AccountID, x.Text }).HasDatabaseName("v6_dataEntries_index_SearchText");
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.AccountID, x.SearchDate })
         .HasDatabaseName("v6_dataEntries_index_SearchDate")
         .IncludeProperties(x => new { x.EntryID, x.Type, x.TransferID, x.EntryValue, x.Paid });
   }
}

internal sealed class BalanceMap : IEntityTypeConfiguration<Balance>
{
   public void Configure(EntityTypeBuilder<Balance> builder)
   {
      builder.ToTable("v6_dataBalance");
      builder.HasKey(x => new { x.ResourceID, x.AccountID, x.Date });
      builder.Property(x => x.ResourceID).KeyColumn();
      builder.Property(x => x.Date).HasColumnType(LegacyColumns.Date);
      builder.Property(x => x.TotalValue).HasColumnType(LegacyColumns.Money);
      builder.Property(x => x.PaidValue).HasColumnType(LegacyColumns.Money);
      builder.RowColumns();
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.Date, x.AccountID }).HasDatabaseName("v6_dataBalance_index_Search");
   }
}

internal sealed class LegacyBudgetMap : IEntityTypeConfiguration<LegacyBudget>
{
   public void Configure(EntityTypeBuilder<LegacyBudget> builder)
   {
      builder.ToTable("v6_dataBudget");
      builder.HasKey(x => x.BudgetID);
      builder.Property(x => x.ResourceID).KeyColumn().IsRequired();
      builder.Property(x => x.Value).HasColumnType(LegacyColumns.Money);
      builder.RowColumns();
      builder.HasOne(x => x.Pattern).WithMany().HasForeignKey(x => x.PatternID).OnDelete(DeleteBehavior.Cascade);
      builder.HasIndex(x => x.PatternID);
      builder.HasIndex(x => new { x.RowStatus, x.ResourceID, x.PatternID })
         .HasDatabaseName("v6_dataBudget_index_Search")
         .IncludeProperties(x => new { x.BudgetID, x.Value });
   }
}
