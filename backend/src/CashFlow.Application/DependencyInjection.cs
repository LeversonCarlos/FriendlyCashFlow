using CashFlow.Application.Abstractions;
using CashFlow.Application.ApiTokens;
using CashFlow.Application.Auditing;
using CashFlow.Application.Budgets;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Identity;
using CashFlow.Application.Insights;
using CashFlow.Application.Invoices;
using CashFlow.Application.Ledger;
using CashFlow.Application.Assistant;
using CashFlow.Application.Messaging;
using CashFlow.Application.Recurrences;
using CashFlow.Application.Statements;
using CashFlow.Application.Transfers;
using CashFlow.Application.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CashFlow.Application;

public static class DependencyInjection
{
   public static IServiceCollection AddApplication(this IServiceCollection services)
   {
      services.TryAddSingleton(TimeProvider.System);
      services.AddScoped<CurrentUser>();
      services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<CurrentUser>());

      services.AddScoped<IDispatcher, Dispatcher>();
      // Order matters: who may call, then whether the input makes sense, then the transaction.
      services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
      services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
      services.AddScoped(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));
      services.AddHandlersAndValidators();

      services.AddSingleton<DateConvention>();
      services.AddScoped<UnitOfWork>();
      services.AddScoped<OperationContext>();
      services.AddScoped<Accounts.CountedAccounts>();
      services.AddScoped<ChangeJournal>();
      services.AddScoped<LedgerChanges>();
      services.AddScoped<LedgerReconciler>();
      services.AddScoped<AuditTrail>();
      services.AddSingleton<AuditRetention>();
      services.AddScoped<Lookups>();
      services.AddScoped<PatternBook>();
      services.AddScoped<EntryMapper>();
      services.AddScoped<EntryFilterBuilder>();
      services.AddScoped<TransferLegs>();
      services.AddScoped<SeriesScheduler>();
      services.AddScoped<AssistantDirectory>();
      services.AddScoped<AssistantKeys>();
      services.AddScoped<StatementReader>();
      services.AddScoped<LedgerStatistics>();
      services.AddScoped<BudgetCalculator>();
      services.AddScoped<InvoiceReader>();
      services.AddScoped<StatementPeriod>();
      services.AddScoped<DescriptionMemory>();
      services.AddScoped<StatementCards>();

      services.AddScoped<Sessions>();
      services.AddScoped<WorkspaceDirectory>();
      services.AddScoped<CurrentUserAccount>();
      services.AddScoped<MemberRules>();
      services.AddScoped<ApiTokenAuthenticator>();
      services.AddSingleton<PasswordPolicy>();
      services.AddSingleton<PasswordKeeper>();
      return services;
   }

   /// <summary>Registers every use case of this assembly: one handler per request, any number of validators.</summary>
   private static void AddHandlersAndValidators(this IServiceCollection services)
   {
      foreach (var type in typeof(DependencyInjection).Assembly.GetTypes().Where(x => x is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
         foreach (var contract in type.GetInterfaces().Where(x => x.IsGenericType))
         {
            var definition = contract.GetGenericTypeDefinition();
            if (definition == typeof(IRequestHandler<,>) || definition == typeof(IValidator<>)) services.AddScoped(contract, type);
         }
   }
}
