using CashFlow.Domain;

namespace CashFlow.Application.Abstractions;

/// <summary>A use case input. Every use case is one request type with exactly one handler.</summary>
public interface IRequest<out TResult>;

/// <summary>Changes state. Runs inside a transaction that also reconciles the ledger aggregates.</summary>
public interface ICommand<out TResult> : IRequest<TResult>;

/// <summary>Reads state. Never changes anything.</summary>
public interface IQuery<out TResult> : IRequest<TResult>;

public interface IRequestHandler<in TRequest, TResult> where TRequest : IRequest<TResult>
{
   Task<TResult> Handle(TRequest request, CancellationToken ct);
}

/// <summary>Entry point of the application layer: finds the handler of a request and runs it through the pipeline.</summary>
public interface IDispatcher
{
   Task<TResult> Send<TResult>(IRequest<TResult> request, CancellationToken ct = default);
}

public delegate Task<TResult> RequestHandlerDelegate<TResult>();

/// <summary>Cross-cutting step around every handler (authorization, validation, transaction).</summary>
public interface IPipelineBehavior<in TRequest, TResult> where TRequest : IRequest<TResult>
{
   Task<TResult> Handle(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken ct);
}

/// <summary>Result of commands that have nothing to return.</summary>
public readonly record struct Unit
{
   public static readonly Unit Value = new();
}

/// <summary>Shape rules of a request, checked before its handler runs. Business rules belong to the domain.</summary>
public interface IValidator<in TRequest>
{
   void Validate(TRequest request, ValidationErrors errors);
}

public sealed class ValidationErrors
{
   private readonly Dictionary<string, List<string>> _errors = [];

   public bool Any => _errors.Count > 0;

   /// <param name="field">Name of the input, in the casing the API exposes.</param>
   /// <param name="message">pt-BR template; translated for the caller.</param>
   public void Add(string field, string message, params object?[] args)
   {
      if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
      list.Add(Common.Loc.T(message, args));
   }

   public IDictionary<string, string[]> ToDictionary() => _errors.ToDictionary(x => x.Key, x => x.Value.ToArray());
}

/// <summary>Minimum workspace role needed to send the request. Without it, any member (viewer) may send it.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequireRoleAttribute(WorkspaceRole role) : Attribute
{
   public WorkspaceRole Role { get; } = role;
}

/// <summary>The request may be sent without being signed in (sign-in, sign-up, session refresh).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AnonymousAttribute : Attribute;

/// <summary>Only a person signed in with a password may send the request; API tokens may not.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class InteractiveOnlyAttribute : Attribute;

/// <summary>The command manages its own persistence, e.g. because it must keep data even when it fails.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class WithoutTransactionAttribute : Attribute;
