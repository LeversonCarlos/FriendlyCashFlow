using CashFlow.Domain;

namespace CashFlow.Application.Abstractions;

public interface IRequest<out TResult>;

public interface ICommand<out TResult> : IRequest<TResult>;

public interface IQuery<out TResult> : IRequest<TResult>;

public interface IRequestHandler<in TRequest, TResult> where TRequest : IRequest<TResult>
{
   Task<TResult> Handle(TRequest request, CancellationToken ct);
}

public interface IDispatcher
{
   Task<TResult> Send<TResult>(IRequest<TResult> request, CancellationToken ct = default);
}

public delegate Task<TResult> RequestHandlerDelegate<TResult>();

public interface IPipelineBehavior<in TRequest, TResult> where TRequest : IRequest<TResult>
{
   Task<TResult> Handle(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken ct);
}

public readonly record struct Unit
{
   public static readonly Unit Value = new();
}

public interface IValidator<in TRequest>
{
   void Validate(TRequest request, ValidationErrors errors);
}

public sealed class ValidationErrors
{
   private readonly Dictionary<string, List<string>> _errors = [];

   public bool Any => _errors.Count > 0;

   public void Add(string field, string message, params object?[] args)
   {
      if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
      list.Add(Common.Loc.T(message, args));
   }

   public IDictionary<string, string[]> ToDictionary() => _errors.ToDictionary(x => x.Key, x => x.Value.ToArray());
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class RequireRoleAttribute(WorkspaceRole role) : Attribute
{
   public WorkspaceRole Role { get; } = role;
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class AnonymousAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class)]
public sealed class InteractiveOnlyAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class)]
public sealed class WithoutTransactionAttribute : Attribute;
