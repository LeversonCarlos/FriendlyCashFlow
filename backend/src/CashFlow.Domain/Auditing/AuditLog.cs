using CashFlow.Domain.Common;

namespace CashFlow.Domain.Auditing;

public class AuditLog : ITenantOwned
{
   public const int SummaryMaxLength = 1000;
   public const int OperationIdMaxLength = 64;
   public const int OperationNoteMaxLength = 200;

   private AuditLog() { }

   public long AuditLogID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public DateTime At { get; private set; }
   public short ActorType { get; private set; }

   public string ActorID { get; private set; } = default!;
   public string ActorName { get; private set; } = default!;

   public string Action { get; private set; } = default!;
   public string? EntityID { get; private set; }
   public string? Summary { get; private set; }

   public string OperationID { get; private set; } = default!;
   public string? OperationNote { get; private set; }

   public int ChangeCount { get; private set; }
   public int UndoneCount { get; private set; }

   public DateTime? UndoneAt { get; private set; }
   public string? UndoneByOperationID { get; private set; }

   public bool CanBeUndone => ChangeCount > UndoneCount;

   public static AuditLog Record(
      string resourceId, ActorType actorType, string actorId, string actorName, string action, string? entityId, string? summary,
      string operationId, string? operationNote = null) => new()
   {
      ResourceID = resourceId,
      At = DateTime.UtcNow,
      ActorType = (short)actorType,
      ActorID = actorId,
      ActorName = actorName,
      Action = action,
      EntityID = entityId,
      Summary = summary is { Length: > SummaryMaxLength } ? summary[..SummaryMaxLength] : summary,
      OperationID = operationId,
      OperationNote = string.IsNullOrWhiteSpace(operationNote) ? null : operationNote
   };

   public void Carries(int changes) => ChangeCount += changes;

   public void Undid(int changes, DateTime at, string operationId)
   {
      UndoneCount = Math.Min(ChangeCount, UndoneCount + changes);
      if (UndoneCount < ChangeCount) return;
      UndoneAt = at;
      UndoneByOperationID = operationId;
   }
}

public class AuditChange : ITenantOwned
{
   private AuditChange() { }

   public long AuditChangeID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long AuditLogID { get; private set; }

   public string EntityType { get; private set; } = default!;
   public long EntityID { get; private set; }
   public string? Before { get; private set; }
   public string? After { get; private set; }
   public DateTime? UndoneAt { get; private set; }
   public string? UndoneByOperationID { get; private set; }

   public long? RestoredAs { get; private set; }

   public bool IsCreation => Before is null;
   public bool IsRemoval => After is null;

   public static AuditChange Of(string resourceId, long auditLogId, string entityType, long entityId, string? before, string? after) => new()
   {
      ResourceID = resourceId,
      AuditLogID = auditLogId,
      EntityType = entityType,
      EntityID = entityId,
      Before = before,
      After = after
   };

   public void Undone(DateTime at, string operationId, long? restoredAs = null)
   {
      UndoneAt = at;
      UndoneByOperationID = operationId;
      RestoredAs = restoredAs;
   }
}
