using CashFlow.Domain.Common;

namespace CashFlow.Domain.Auditing;

/// <summary>
/// Who did what in a workspace. One row per command; the rows of one round of work share an
/// <see cref="OperationID"/>, and what each command changed is kept in <see cref="AuditChange"/>.
/// </summary>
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

   /// <summary>The user id of a person, or the id of the API token that made the call.</summary>
   public string ActorID { get; private set; } = default!;
   public string ActorName { get; private set; } = default!;

   /// <summary>Dotted event name, e.g. <c>entry.create</c>, <c>entry.bulk-update</c>, <c>import.csv</c>.</summary>
   public string Action { get; private set; } = default!;
   public string? EntityID { get; private set; }
   public string? Summary { get; private set; }

   /// <summary>The round of work this command belongs to: sent by the client to group many calls, or generated per request.</summary>
   public string OperationID { get; private set; } = default!;
   public string? OperationNote { get; private set; }

   /// <summary>How many records this command changed in a way that can be reverted.</summary>
   public int ChangeCount { get; private set; }
   public int UndoneCount { get; private set; }

   /// <summary>Set when every change of the command was reverted.</summary>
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

/// <summary>
/// One record as it was before and after a command, as JSON mementos. A null <see cref="Before"/> means
/// the command created it; a null <see cref="After"/> means the command removed it.
/// </summary>
public class AuditChange : ITenantOwned
{
   private AuditChange() { }

   public long AuditChangeID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public long AuditLogID { get; private set; }

   /// <summary><c>entry</c>, <c>recurrence</c> or <c>budget</c>.</summary>
   public string EntityType { get; private set; } = default!;
   public long EntityID { get; private set; }
   public string? Before { get; private set; }
   public string? After { get; private set; }
   public DateTime? UndoneAt { get; private set; }
   public string? UndoneByOperationID { get; private set; }

   /// <summary>Id the record received when the undo brought it back; ids of removed rows are never reused.</summary>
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
