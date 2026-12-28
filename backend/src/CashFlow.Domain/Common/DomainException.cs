namespace CashFlow.Domain.Common;

/// <summary>
/// A business rule was violated. <see cref="Exception.Message"/> is a pt-BR template with
/// positional placeholders; the outer layers translate and format it for the caller.
/// </summary>
public class DomainException(string message, params object?[] args) : Exception(message)
{
   public object?[] Args { get; } = args;

   /// <summary>Name of the input the rule refers to, when there is one.</summary>
   public string? Field { get; init; }
}

/// <summary>Input checks shared by the entities.</summary>
public static class Require
{
   public static string Text(string? value, string field, int maxLength)
   {
      var text = (value ?? string.Empty).Trim();
      if (text.Length == 0) throw new DomainException("Preencha este campo.") { Field = field };
      if (text.Length > maxLength) throw new DomainException("O texto deve ter no máximo {0} caracteres.", maxLength) { Field = field };
      return text;
   }

   /// <summary>Amounts are stored positive, with two decimals; the sign is given by the entry type.</summary>
   public static decimal Amount(decimal value, string field)
   {
      var amount = Math.Round(Math.Abs(value), 2);
      if (amount == 0) throw new DomainException("Informe um valor diferente de zero.") { Field = field };
      if (amount > 9_999_999_999_999.99m) throw new DomainException("Valor acima do limite suportado.") { Field = field };
      return amount;
   }

   public static DateTime Date(DateTime value, string field)
   {
      if (value.Year is < 1900 or > 2200) throw new DomainException("Data inválida.") { Field = field };
      return value;
   }

   public static short? DayOfMonth(short? value, string field)
   {
      if (value is < 1 or > 31) throw new DomainException("Informe um dia entre 1 e 31.") { Field = field };
      return value;
   }
}
