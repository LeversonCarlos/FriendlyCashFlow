using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Ledger;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using CashFlow.Domain.Statements;

namespace CashFlow.Application.Statements;

/// <param name="MinValue">From this amount on; any when omitted.</param>
/// <param name="MaxValue">Up to this amount, included; any when omitted.</param>
/// <param name="Days">Days of the week it is for, from 0 (Sunday) to 6 (Saturday).</param>
/// <param name="Text">The description the entry gets.</param>
public sealed record StatementRuleDto(decimal? MinValue, decimal? MaxValue, IReadOnlyList<int> Days, string Text, long? CategoryId, string? CategoryText = null);

/// <summary>What a statement description means, by amount and day of the week: as it was written, or as it was learned.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record GetStatementRulesQuery(string Text, EntryType Type = EntryType.Expense) : IQuery<IReadOnlyList<StatementRuleDto>>;

/// <summary>Writes the rules of a statement description, in place of the ones it has. An empty list forgets the description.</summary>
[RequireRole(WorkspaceRole.Editor)]
public sealed record SaveStatementRulesCommand(string Text, EntryType Type, IReadOnlyList<StatementRuleDto> Rules) : ICommand<IReadOnlyList<StatementRuleDto>>
{
   public const int MaxRules = 50;
   public const decimal MaxValue = 9_999_999_999_999.99m;
}

internal sealed class SaveStatementRulesValidator : IValidator<SaveStatementRulesCommand>
{
   public void Validate(SaveStatementRulesCommand request, ValidationErrors errors)
   {
      if (DescriptionMemory.KeyOf(request.Text).Length == 0) errors.Add("text", "Este texto não tem palavras que o reconheçam.");
      if (request.Rules is null) errors.Add("rules", "Preencha este campo.");
      else if (request.Rules.Count > SaveStatementRulesCommand.MaxRules) errors.Add("rules", "Envie no máximo {0} regras.", SaveStatementRulesCommand.MaxRules);
      else
      {
         for (var i = 0; i < request.Rules.Count; i++)
         {
            var (rule, field) = (request.Rules[i], $"rules[{i}].");
            if (string.IsNullOrWhiteSpace(rule?.Text)) errors.Add(field + "text", "Preencha este campo.");
            else if (rule.Text.Trim().Length > Entry.TextMaxLength) errors.Add(field + "text", "O texto deve ter no máximo {0} caracteres.", Entry.TextMaxLength);
            if (rule?.Days is not { Count: > 0 } || rule.Days.Any(x => x is < 0 or > 6)) errors.Add(field + "days", "Escolha ao menos um dia.");
            if (rule?.MinValue < 0 || rule?.MaxValue <= 0) errors.Add(field + "minValue", "Informe um valor diferente de zero.");
            else if (rule?.MinValue > SaveStatementRulesCommand.MaxValue || rule?.MaxValue > SaveStatementRulesCommand.MaxValue) errors.Add(field + "maxValue", "Valor acima do limite suportado.");
            else if (rule?.MinValue > rule?.MaxValue) errors.Add(field + "maxValue", "O valor final é menor que o inicial.");
         }
      }
   }
}

internal sealed class GetStatementRulesHandler(DescriptionMemory memory, Lookups lookups) : IRequestHandler<GetStatementRulesQuery, IReadOnlyList<StatementRuleDto>>
{
   public async Task<IReadOnlyList<StatementRuleDto>> Handle(GetStatementRulesQuery request, CancellationToken ct)
   {
      await memory.LoadAsync(ct);
      return await RulesAsync(memory, lookups, request.Type, request.Text, ct);
   }

   internal static async Task<IReadOnlyList<StatementRuleDto>> RulesAsync(DescriptionMemory memory, Lookups lookups, EntryType type, string text, CancellationToken ct)
   {
      var categories = await lookups.CategoriesAsync(ct);
      return [.. memory.RulesOf(type, text ?? string.Empty).Select(x => new StatementRuleDto(
         x.MinValue, x.MaxValue, [.. Enumerable.Range(0, 7).Where(day => x.Days.HasFlag((WeekDays)(1 << day)))],
         x.Text, x.CategoryId, x.CategoryId is { } id ? categories.GetValueOrDefault(id)?.HierarchyText : null))];
   }
}

internal sealed class SaveStatementRulesHandler(DescriptionMemory memory, Lookups lookups, AuditTrail audit)
   : IRequestHandler<SaveStatementRulesCommand, IReadOnlyList<StatementRuleDto>>
{
   public async Task<IReadOnlyList<StatementRuleDto>> Handle(SaveStatementRulesCommand request, CancellationToken ct)
   {
      await memory.LoadAsync(ct);
      var categories = await lookups.CategoriesAsync(ct);
      var rules = request.Rules.Select(x => new DescriptionRule(
         x.MinValue is > 0 ? Math.Round(x.MinValue.Value, 2) : null, x.MaxValue is { } max ? Math.Round(max, 2) : null,
         x.Days.Aggregate(WeekDays.None, (days, day) => days | (WeekDays)(1 << day)), x.Text.Trim(), x.CategoryId is > 0 ? x.CategoryId : null)).ToList();

      for (var i = 0; i < rules.Count; i++)
      {
         if (rules[i].CategoryId is { } id && categories.GetValueOrDefault(id)?.Type != (short)request.Type)
            throw Errors.Validation($"rules[{i}].categoryId", "Categoria não encontrada.");
         // Two answers for the same amount on the same day would leave the choice to chance.
         if (rules.Take(i).FirstOrDefault(rules[i].Meets) is { } other)
            throw Errors.Validation($"rules[{i}]", "“{0}” e “{1}” valem para o mesmo dia e valor. Separe pelos dias ou pelos limites.", other.Text, rules[i].Text);
      }

      memory.Write(request.Type, request.Text, rules);
      audit.Record("statement.rules", null, request.Text.Trim());
      return await GetStatementRulesHandler.RulesAsync(memory, lookups, request.Type, request.Text, ct);
   }
}
