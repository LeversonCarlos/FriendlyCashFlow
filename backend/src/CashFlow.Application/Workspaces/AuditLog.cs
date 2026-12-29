using System.Text.Json;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Auditing;
using CashFlow.Application.Common;
using CashFlow.Domain;
using CashFlow.Domain.Auditing;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Workspaces;

/// <param name="Actor"><c>user</c>, <c>apiToken</c> or <c>system</c>.</param>
/// <param name="ActorName">Name of the person, or of the API token that made the call.</param>
/// <param name="TokenId">Id of the API token, when the call was made with one.</param>
/// <param name="Action">Dotted event name, e.g. <c>entry.bulk-update</c>.</param>
/// <param name="OperationId">The round of work this record belongs to; see the <c>X-Operation-Id</c> header.</param>
/// <param name="Changes">How many records were changed in a way that can be reverted.</param>
/// <param name="Undone">How many of those changes were already reverted.</param>
/// <param name="Undoable">There is still something to revert, and the record is inside the retention of the installation.</param>
/// <param name="IsUndone">Everything this record changed was reverted.</param>
public sealed record AuditDto(
   long Id, DateTime At, string Actor, string ActorName, long? TokenId, string Action, string? EntityId, string? Summary,
   string OperationId, string? OperationNote, int Changes, int Undone, bool Undoable, bool IsUndone,
   DateTime? UndoneAt, string? UndoneByOperationId);

/// <param name="Kind"><c>created</c>, <c>updated</c> or <c>removed</c>.</param>
/// <param name="Before">The record before the command; absent when it was created.</param>
/// <param name="After">The record after the command; absent when it was removed.</param>
/// <param name="RestoredAs">Id the record received when an undo brought it back.</param>
public sealed record AuditChangeDto(
   long Id, string Entity, long EntityId, string Kind, JsonElement? Before, JsonElement? After, bool Undone, long? RestoredAs);

public sealed record AuditDetailDto(AuditDto Record, IReadOnlyList<AuditChangeDto> Changes, bool Truncated);

public sealed record ActionCountDto(string Action, int Count);

/// <summary>One round of work: every record that shares an operation id.</summary>
/// <param name="Records">Audit records of the operation inside the requested period.</param>
/// <param name="Undoable">Changes that can still be reverted.</param>
public sealed record OperationDto(
   string OperationId, string? Note, string Actor, string ActorName, long? TokenId, DateTime FirstAt, DateTime LastAt,
   int Records, int Changes, int Undoable, IReadOnlyList<ActionCountDto> Actions);

/// <summary>Filters of the audit trail. Dates are calendar days in the time zone of the server.</summary>
public sealed record AuditFilter
{
   public DateOnly? From { get; init; }
   public DateOnly? To { get; init; }

   /// <summary><c>person</c>, <c>token</c> or <c>system</c>.</summary>
   public string? Actor { get; init; }
   public long? TokenId { get; init; }
   public string? OperationId { get; init; }

   /// <summary>First part of the action: <c>entry</c>, <c>transfer</c>, <c>budget</c>, <c>statement</c>…</summary>
   public string? Entity { get; init; }

   /// <summary>Everything that touched one record, e.g. the id of an entry.</summary>
   public string? EntityId { get; init; }
   public bool? Undoable { get; init; }
}

/// <summary>What was changed in the workspace, by whom (person or API token), newest first.</summary>
[RequireRole(WorkspaceRole.Owner)]
public sealed record ListAuditQuery(AuditFilter Filter, int Page = 1, int PageSize = 50) : IQuery<Paged<AuditDto>>;

/// <summary>One audit record with the before/after of everything it changed.</summary>
[RequireRole(WorkspaceRole.Owner)]
public sealed record GetAuditRecordQuery(long Id) : IQuery<AuditDetailDto>;

/// <summary>The rounds of work of a period, newest first: who, when, what kind of changes and how much can still be reverted.</summary>
[RequireRole(WorkspaceRole.Owner)]
public sealed record ListOperationsQuery(AuditFilter Filter, int Page = 1, int PageSize = 50) : IQuery<Paged<OperationDto>>;

internal sealed class ListAuditHandler(IAppDbContext db, DateConvention dates, AuditRetention retention) : IRequestHandler<ListAuditQuery, Paged<AuditDto>>
{
   public async Task<Paged<AuditDto>> Handle(ListAuditQuery request, CancellationToken ct)
   {
      var page = Math.Max(1, request.Page);
      var pageSize = Math.Clamp(request.PageSize, 1, 200);
      var query = AuditQueries.Apply(db, request.Filter, dates, retention);
      var total = await query.CountAsync(ct);
      var rows = await query
         .OrderByDescending(x => x.AuditLogID)
         .Skip((page - 1) * pageSize).Take(pageSize)
         .ToListAsync(ct);
      return new Paged<AuditDto>([.. rows.Select(x => AuditQueries.Map(x, retention))], page, pageSize, total);
   }
}

internal sealed class GetAuditRecordHandler(IAppDbContext db, AuditRetention retention) : IRequestHandler<GetAuditRecordQuery, AuditDetailDto>
{
   private const int MaxChanges = 500;

   public async Task<AuditDetailDto> Handle(GetAuditRecordQuery request, CancellationToken ct)
   {
      var record = await db.AuditLogs.AsNoTracking().FirstOrDefaultAsync(x => x.AuditLogID == request.Id, ct)
         ?? throw Errors.NotFound("Registro de auditoria");
      var changes = await db.AuditChanges.AsNoTracking()
         .Where(x => x.AuditLogID == record.AuditLogID)
         .OrderBy(x => x.AuditChangeID).Take(MaxChanges)
         .ToListAsync(ct);

      return new AuditDetailDto(
         AuditQueries.Map(record, retention),
         [.. changes.Select(x => new AuditChangeDto(
            x.AuditChangeID, x.EntityType, x.EntityID, x.IsCreation ? "created" : x.IsRemoval ? "removed" : "updated",
            Parse(x.Before), Parse(x.After), x.UndoneAt.HasValue, x.RestoredAs))],
         // Fewer than the record counts also when its before and after were let go: that is not a cut.
         Truncated: changes.Count == MaxChanges && record.ChangeCount > MaxChanges);
   }

   private static JsonElement? Parse(string? json)
   {
      if (json is null) return null;
      using var document = JsonDocument.Parse(json);
      return document.RootElement.Clone();
   }
}

internal sealed class ListOperationsHandler(IAppDbContext db, DateConvention dates, AuditRetention retention) : IRequestHandler<ListOperationsQuery, Paged<OperationDto>>
{
   public async Task<Paged<OperationDto>> Handle(ListOperationsQuery request, CancellationToken ct)
   {
      var page = Math.Max(1, request.Page);
      var pageSize = Math.Clamp(request.PageSize, 1, 200);
      var query = AuditQueries.Apply(db, request.Filter, dates, retention);
      var since = retention.Since;

      var operations = query.GroupBy(x => x.OperationID).Select(g => new
      {
         OperationID = g.Key,
         FirstId = g.Min(x => x.AuditLogID),
         LastId = g.Max(x => x.AuditLogID),
         FirstAt = g.Min(x => x.At),
         LastAt = g.Max(x => x.At),
         Records = g.Count(),
         Changes = g.Sum(x => x.ChangeCount),
         Undoable = g.Sum(x => x.At >= since ? x.ChangeCount - x.UndoneCount : 0)
      });
      var total = await operations.CountAsync(ct);
      var rows = await operations.OrderByDescending(x => x.LastId).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

      var ids = rows.Select(x => x.OperationID).ToList();
      var firstIds = rows.Select(x => x.FirstId).ToList();
      var actions = await query.Where(x => ids.Contains(x.OperationID))
         .GroupBy(x => new { x.OperationID, x.Action })
         .Select(g => new { g.Key.OperationID, g.Key.Action, Count = g.Count() })
         .ToListAsync(ct);
      var heads = await db.AuditLogs.AsNoTracking().Where(x => firstIds.Contains(x.AuditLogID)).ToDictionaryAsync(x => x.AuditLogID, ct);

      return new Paged<OperationDto>(
         [.. rows.Select(row =>
         {
            var head = heads[row.FirstId];
            return new OperationDto(
               row.OperationID, head.OperationNote, AuditQueries.ActorName((ActorType)head.ActorType), head.ActorName, AuditQueries.TokenId(head),
               DateTime.SpecifyKind(row.FirstAt, DateTimeKind.Utc), DateTime.SpecifyKind(row.LastAt, DateTimeKind.Utc),
               row.Records, row.Changes, row.Undoable,
               [.. actions.Where(x => x.OperationID == row.OperationID).OrderByDescending(x => x.Count).ThenBy(x => x.Action).Select(x => new ActionCountDto(x.Action, x.Count))]);
         })],
         page, pageSize, total);
   }
}

internal static class AuditQueries
{
   public static IQueryable<AuditLog> Apply(IAppDbContext db, AuditFilter filter, DateConvention dates, AuditRetention retention)
   {
      var query = db.AuditLogs.AsNoTracking();
      if (filter.From is { } from)
      {
         var start = dates.UtcStartOf(from);
         query = query.Where(x => x.At >= start);
      }
      if (filter.To is { } to)
      {
         var end = dates.UtcStartOf(to.AddDays(1));
         query = query.Where(x => x.At < end);
      }
      if (ParseActor(filter.Actor) is { } actor)
      {
         var type = (short)actor;
         query = query.Where(x => x.ActorType == type);
      }
      if (filter.TokenId is { } tokenId)
      {
         var id = tokenId.ToString();
         query = query.Where(x => x.ActorType == (short)ActorType.ApiToken && x.ActorID == id);
      }
      if (!string.IsNullOrWhiteSpace(filter.OperationId)) query = query.Where(x => x.OperationID == filter.OperationId);
      if (!string.IsNullOrWhiteSpace(filter.Entity))
      {
         var prefix = filter.Entity.Trim().ToLowerInvariant() + ".";
         query = query.Where(x => x.Action.StartsWith(prefix));
      }
      if (!string.IsNullOrWhiteSpace(filter.EntityId))
      {
         var text = filter.EntityId.Trim();
         var number = long.TryParse(text, out var parsed) ? parsed : (long?)null;
         query = query.Where(x => x.EntityID == text
            || (number != null && db.AuditChanges.Any(c => c.AuditLogID == x.AuditLogID && c.EntityID == number)));
      }
      if (filter.Undoable is { } undoable)
      {
         var since = retention.Since;
         query = query.Where(x => (x.ChangeCount > x.UndoneCount && x.At >= since) == undoable);
      }
      return query;
   }

   public static AuditDto Map(AuditLog x, AuditRetention retention) => new(
      x.AuditLogID, DateTime.SpecifyKind(x.At, DateTimeKind.Utc), ActorName((ActorType)x.ActorType), x.ActorName, TokenId(x), x.Action, x.EntityID, x.Summary,
      x.OperationID, x.OperationNote, x.ChangeCount, x.UndoneCount, x.CanBeUndone && retention.Holds(x.At), x.ChangeCount > 0 && !x.CanBeUndone,
      x.UndoneAt.HasValue ? DateTime.SpecifyKind(x.UndoneAt.Value, DateTimeKind.Utc) : null, x.UndoneByOperationID);

   public static long? TokenId(AuditLog x) =>
      x.ActorType == (short)ActorType.ApiToken && long.TryParse(x.ActorID, out var id) ? id : null;

   public static string ActorName(ActorType type) => type switch
   {
      ActorType.ApiToken => "apiToken",
      ActorType.System => "system",
      _ => "user"
   };

   private static ActorType? ParseActor(string? actor) => actor?.Trim().ToLowerInvariant() switch
   {
      null or "" => null,
      "person" or "user" => ActorType.User,
      "token" or "apitoken" => ActorType.ApiToken,
      "system" => ActorType.System,
      _ => throw Errors.Validation("actor", "Valor inválido. Use um destes: {0}.", "person, token, system")
   };
}
