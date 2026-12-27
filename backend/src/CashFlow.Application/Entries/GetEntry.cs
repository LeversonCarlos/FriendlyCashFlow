using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Entries;

public sealed record GetEntryQuery(long Id) : IQuery<EntryDto>;

internal sealed class GetEntryHandler(IAppDbContext db, EntryMapper mapper) : IRequestHandler<GetEntryQuery, EntryDto>
{
   public async Task<EntryDto> Handle(GetEntryQuery request, CancellationToken ct)
   {
      var entry = await db.Entries.AsNoTracking().FirstOrDefaultAsync(x => x.EntryID == request.Id, ct)
         ?? throw Errors.NotFound("Lançamento");
      return await mapper.MapAsync(entry, ct);
   }
}
