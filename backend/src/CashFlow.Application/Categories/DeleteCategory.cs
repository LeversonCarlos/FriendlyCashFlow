using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Categories;

[RequireRole(WorkspaceRole.Editor)]
public sealed record DeleteCategoryCommand(long Id) : ICommand<Unit>;

internal sealed class DeleteCategoryHandler(IAppDbContext db, AuditTrail audit) : IRequestHandler<DeleteCategoryCommand, Unit>
{
   public async Task<Unit> Handle(DeleteCategoryCommand request, CancellationToken ct)
   {
      var category = await db.Categories.FirstOrDefaultAsync(x => x.CategoryID == request.Id, ct) ?? throw Errors.NotFound("Categoria");
      if (await db.Categories.AnyAsync(x => x.ParentID == request.Id, ct))
         throw Errors.Conflict("Esta categoria possui subcategorias. Remova ou mova as subcategorias primeiro.");
      if (await db.Entries.AnyAsync(x => x.CategoryID == request.Id, ct))
         throw Errors.Conflict("Esta categoria possui lançamentos. Use a edição em massa para movê-los antes de remover.");

      category.Remove();
      var budget = await db.CategoryBudgets.FirstOrDefaultAsync(x => x.CategoryID == request.Id, ct);
      if (budget is not null) db.CategoryBudgets.Remove(budget);
      audit.Record("category.delete", category.CategoryID, category.HierarchyText);
      return Unit.Value;
   }
}
