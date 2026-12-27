using CashFlow.Domain.Common;

namespace CashFlow.Domain.Auditing;

/// <summary>Who did what in a workspace. Append-only.</summary>
public class AuditLog : ITenantOwned
{
   public const int SummaryMaxLength = 1000;

   private AuditLog() { }

   public long AuditLogID { get; private set; }
   public string ResourceID { get; private set; } = default!;
   public DateTime At { get; private set; }
   public short ActorType { get; private set; }
   public string ActorID { get; private set; } = default!;
   public string ActorName { get; private set; } = default!;

   /// <summary>Dotted event name, e.g. <c>entry.create</c>, <c>entry.bulk-update</c>, <c>import.csv</c>.</summary>
   public string Action { get; private set; } = default!;
   public string? EntityID { get; private set; }
   public string? Summary { get; private set; }

   public static AuditLog Record(string resourceId, ActorType actorType, string actorId, string actorName, string action, string? entityId, string? summary) => new()
   {
      ResourceID = resourceId,
      At = DateTime.UtcNow,
      ActorType = (short)actorType,
      ActorID = actorId,
      ActorName = actorName,
      Action = action,
      EntityID = entityId,
      Summary = summary is { Length: > SummaryMaxLength } ? summary[..SummaryMaxLength] : summary
   };
}
