using System.Collections.Concurrent;
using CashFlow.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace CashFlow.Application.Messaging;

/// <summary>
/// Resolves the handler of a request from the container and wraps it with the registered behaviors.
/// The reflection needed to close the generic types happens once per request type.
/// </summary>
internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
   private static readonly ConcurrentDictionary<Type, object> Invokers = new();

   public Task<TResult> Send<TResult>(IRequest<TResult> request, CancellationToken ct = default)
   {
      ArgumentNullException.ThrowIfNull(request);
      var invoker = (Invoker<TResult>)Invokers.GetOrAdd(request.GetType(),
         static (type, result) => Activator.CreateInstance(typeof(Invoker<,>).MakeGenericType(type, result))!, typeof(TResult));
      return invoker.Invoke(request, services, ct);
   }

   private abstract class Invoker<TResult>
   {
      public abstract Task<TResult> Invoke(IRequest<TResult> request, IServiceProvider services, CancellationToken ct);
   }

   private sealed class Invoker<TRequest, TResult> : Invoker<TResult> where TRequest : IRequest<TResult>
   {
      public override Task<TResult> Invoke(IRequest<TResult> request, IServiceProvider services, CancellationToken ct)
      {
         var typed = (TRequest)request;
         var handler = services.GetRequiredService<IRequestHandler<TRequest, TResult>>();
         RequestHandlerDelegate<TResult> pipeline = () => handler.Handle(typed, ct);

         // Behaviors run in registration order, so the chain is built from the last one inwards.
         foreach (var behavior in services.GetServices<IPipelineBehavior<TRequest, TResult>>().Reverse())
         {
            var next = pipeline;
            pipeline = () => behavior.Handle(typed, next, ct);
         }
         return pipeline();
      }
   }
}
