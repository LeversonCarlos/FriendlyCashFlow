using System.Reflection;
using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Domain;

namespace CashFlow.Application.Messaging;

/// <summary>
/// First gate of every use case: the caller must be signed in, hold the role the request asks for
/// and, when the request is interactive-only, be a person rather than an API token.
/// </summary>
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

/// <summary>Runs the validators of the request and stops with every failure found, not only the first.</summary>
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

/// <summary>
/// Every command runs inside a <see cref="UnitOfWork"/>. Queries pass straight through, and so does a
/// command dispatched by another one, which joins the transaction already open.
/// </summary>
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
