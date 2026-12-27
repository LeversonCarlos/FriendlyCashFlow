using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

/// <param name="Actor"><c>user</c>, <c>apiToken</c> or <c>system</c>.</param>
/// <param name="Action">Dotted event name, e.g. <c>entry.bulk-update</c>.</param>
public sealed record AuditDto(long Id, DateTime At, string Actor, string ActorName, string Action, string? EntityId, string? Summary);

/// <summary>What was changed in the workspace, by whom (person or API token), newest first.</summary>
[RequireRole(WorkspaceRole.Owner)]
public sealed record ListAuditQuery(int Page = 1, int PageSize = 50) : IQuery<Paged<AuditDto>>;

internal sealed class ListAuditHandler(IAppDbContext db) : IRequestHandler<ListAuditQuery, Paged<AuditDto>>
{
   public async Task<Paged<AuditDto>> Handle(ListAuditQuery request, CancellationToken ct)
   {
      var page = Math.Max(1, request.Page);
      var pageSize = Math.Clamp(request.PageSize, 1, 200);
      var total = await db.AuditLogs.CountAsync(ct);
      var rows = await db.AuditLogs.AsNoTracking()
         .OrderByDescending(x => x.AuditLogID)
         .Skip((page - 1) * pageSize).Take(pageSize)
         .ToListAsync(ct);

      return new Paged<AuditDto>(
         [.. rows.Select(x => new AuditDto(
            x.AuditLogID, DateTime.SpecifyKind(x.At, DateTimeKind.Utc), ActorName((ActorType)x.ActorType), x.ActorName, x.Action, x.EntityID, x.Summary))],
         page, pageSize, total);
   }

   private static string ActorName(ActorType type) => type switch
   {
      ActorType.ApiToken => "apiToken",
      ActorType.System => "system",
      _ => "user"
   };
}
