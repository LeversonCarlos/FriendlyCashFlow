namespace CashFlow.Domain.Common;

/// <summary>Table of version 6 (v6_*). Its schema is frozen, so a rollback stays possible.</summary>
public abstract class LegacyEntity
{
   public short RowStatus { get; protected set; } = (short)Domain.RowStatus.Active;
   public DateTime RowDate { get; protected set; } = DateTime.Now;

   public bool IsActive => RowStatus == (short)Domain.RowStatus.Active;

   public void Remove() => RowStatus = (short)Domain.RowStatus.Removed;
}

public interface ITenantOwned
{
   string ResourceID { get; }
}
