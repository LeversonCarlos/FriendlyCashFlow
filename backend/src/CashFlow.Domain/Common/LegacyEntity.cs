namespace CashFlow.Domain.Common;

/// <summary>
/// Base of every table inherited from the previous versions (v6_*).
/// The physical schema of these tables is frozen: the application reads and writes them exactly like the
/// legacy application does, so a rollback remains possible.
/// </summary>
public abstract class LegacyEntity
{
   public short RowStatus { get; protected set; } = (short)Domain.RowStatus.Active;
   public DateTime RowDate { get; protected set; } = DateTime.Now;

   public bool IsActive => RowStatus == (short)Domain.RowStatus.Active;

   /// <summary>Soft delete: the row stays, so history that points to it can still show its name.</summary>
   public void Remove() => RowStatus = (short)Domain.RowStatus.Removed;
}

/// <summary>Rows that belong to a workspace (tenant). <c>ResourceID</c> is the tenant discriminator.</summary>
public interface ITenantOwned
{
   string ResourceID { get; }
}
