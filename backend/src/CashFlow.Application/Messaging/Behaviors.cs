using System.Reflection;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;

namespace CashFlow.Application.Messaging;

internal sealed class AuthorizationBehavior<TRequest, TResult>(ICurrentUser user)
   : IPipelineBehavior<TRequest, TResult> where TRequest : IRequest<TResult>
{
   private static readonly bool Anonymous = typeof(TRequest).GetCustomAttribute<AnonymousAttribute>() is not null;
   private static readonly bool InteractiveOnly = typeof(TRequest).GetCustomAttribute<InteractiveOnlyAttribute>() is not null;
   private static readonly WorkspaceRole Minimum = typeof(TRequest).GetCustomAttribute<RequireRoleAttribute>()?.Role ?? WorkspaceRole.Viewer;

   public Task<TResult> Handle(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken ct)
   {
      if (Anonymous) return next();
      if (!user.IsAuthenticated) throw Errors.Unauthorized();
      if (InteractiveOnly && user.ActorType != ActorType.User)
         throw Errors.Forbidden("Esta operação exige um usuário autenticado com senha; tokens de API não podem executá-la.");
      if (user.Role < Minimum) throw Errors.Forbidden();
      return next();
   }
}

internal sealed class ValidationBehavior<TRequest, TResult>(IEnumerable<IValidator<TRequest>> validators)
   : IPipelineBehavior<TRequest, TResult> where TRequest : IRequest<TResult>
{
   public Task<TResult> Handle(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken ct)
   {
      var errors = new ValidationErrors();
      foreach (var validator in validators) validator.Validate(request, errors);
      if (errors.Any) throw Errors.Validation(errors.ToDictionary());
      return next();
   }
}

internal sealed class UnitOfWorkBehavior<TRequest, TResult>(IAppDbContext db, UnitOfWork unitOfWork)
   : IPipelineBehavior<TRequest, TResult> where TRequest : IRequest<TResult>
{
   private static readonly bool Transactional = typeof(ICommand<TResult>).IsAssignableFrom(typeof(TRequest))
      && typeof(TRequest).GetCustomAttribute<WithoutTransactionAttribute>() is null;

   public async Task<TResult> Handle(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken ct)
   {
      if (!Transactional || db.Database.CurrentTransaction is not null) return await next();
      return await unitOfWork.RunAsync(() => next(), ct);
   }
}
