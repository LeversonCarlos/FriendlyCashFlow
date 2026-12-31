using CashFlow.Application.Statements;

namespace CashFlow.UnitTests.Application;

/// <summary>Every statement here is made up: the shapes are the ones banks use, the content is not anybody's.</summary>
public class StatementParserTests
{
   private static readonly DateOnly March = new(2026, 3, 31);

   [Fact]
   public void Text_copied_from_an_invoice_becomes_lines_and_the_rest_is_skipped()
   {
      const string text = """
         FATURA CARTAO EXEMPLO
         Vencimento 10/03/2026
         05/02 PADARIA ESTRELA 0123 SAO PAULO 23,90
         07/02 LOJA DO BAIRRO PARCELA 03/10 150,00
         28/11 MAGAZINE EXEMPLO 3/10 1.234,56
         10/02 ESTORNO LOJA DO BAIRRO -50,00
         08/02 PAGAMENTO EFETUADO 2.000,00-
         Total da fatura 1.358,46
         """;

      var statement = StatementParser.Parse(text, March);

      Assert.Equal("text", statement.Format);
      Assert.Equal(3, statement.Skipped);
      Assert.Equal(1358.46m, statement.Total);
      Assert.Equal(
      [
         new StatementLine(new DateOnly(2026, 2, 5), "PADARIA ESTRELA 0123 SAO PAULO", 23.90m, "purchase"),
         new StatementLine(new DateOnly(2026, 2, 7), "LOJA DO BAIRRO", 150m, "purchase", new StatementInstallment(3, 10)),
         // No year on the statement: November can only be the one before the invoice.
         new StatementLine(new DateOnly(2025, 11, 28), "MAGAZINE EXEMPLO", 1234.56m, "purchase", new StatementInstallment(3, 10)),
         new StatementLine(new DateOnly(2026, 2, 10), "ESTORNO LOJA DO BAIRRO", -50m, "refund"),
         new StatementLine(new DateOnly(2026, 2, 8), "PAGAMENTO EFETUADO", -2000m, "payment")
      ], statement.Lines);
   }

   [Fact]
   public void An_invoice_that_writes_a_dash_before_each_purchase_and_a_plus_before_the_payment_still_ends_with_charges_positive()
   {
      // The layout of a real invoice: a column left empty prints as a dash, and only what was paid carries a sign.
      const string text = """
         Despesas da fatura
         CARTÃO 0000****1111
         Data Movimentação Beneficiário Valor
         15 de out. 2026 MERCADO EXEMPLO-5036 - R$ 93,75
         20 de out. 2026 PAGTO DEBITO AUTOMATICO - + R$ 1.250,00
         01 de nov. 2026 PADARIA EXEMPLO - R$ 36,99
         Total CARTÃO 0000****1111 R$ 130,74
         """;

      var statement = StatementParser.Parse(text, new DateOnly(2026, 11, 1));

      Assert.Equal(130.74m, statement.Total);
      Assert.Equal(
      [
         new StatementLine(new DateOnly(2026, 10, 15), "MERCADO EXEMPLO-5036", 93.75m, "purchase", Card: "1111"),
         new StatementLine(new DateOnly(2026, 10, 20), "PAGTO DEBITO AUTOMATICO", -1250m, "payment", Card: "1111"),
         new StatementLine(new DateOnly(2026, 11, 1), "PADARIA EXEMPLO", 36.99m, "purchase", Card: "1111")
      ], statement.Lines);
   }

   [Fact]
   public void An_invoice_that_prints_the_card_before_each_shop_and_a_typographic_minus_on_the_payment_keeps_the_card_apart()
   {
      // The layout of a real invoice: the masked card comes before the shop, and what was paid has "−R$".
      const string text = """
         TRANSAÇÕES DE 14 NOV A 14 DEZ
         Fulano Exemplo R$ 98,81
         16 NOV •••• 1111 Streaming.Com R$ 44,90
         16 NOV •••• 2222 Mercado*Exemplo R$ 53,91
         Pagamentos -R$ 1.250,00
         23 NOV Pagamento em 23 NOV −R$ 1.250,00
         """;

      var statement = StatementParser.Parse(text, new DateOnly(2026, 12, 1));

      Assert.Equal(98.81m, statement.Total);
      Assert.Equal(
      [
         new StatementLine(new DateOnly(2026, 11, 16), "Streaming.Com", 44.90m, "purchase", Card: "1111"),
         new StatementLine(new DateOnly(2026, 11, 16), "Mercado*Exemplo", 53.91m, "purchase", Card: "2222"),
         new StatementLine(new DateOnly(2026, 11, 23), "Pagamento em 23 NOV", -1250m, "payment")
      ], statement.Lines);
   }

   [Fact]
   public void A_file_with_a_space_or_a_typographic_minus_before_the_value_keeps_refunds_negative()
   {
      const string csv = "date,title,amount\n2026-11-12,Loja Exemplo,\"779,19\"\n2026-11-12,Corrida Exemplo,\"10,94\"\n2026-11-11,Ajuste a crédito,\"- 260,00\"\n2026-10-21,Pagamento recebido,\"− 1.250,00\"";

      var statement = StatementParser.Parse(csv, new DateOnly(2026, 11, 1));

      Assert.Equal([779.19m, 10.94m, -260m, -1250m], statement.Lines.Select(x => x.Amount));
      Assert.Equal(["purchase", "purchase", "refund", "payment"], statement.Lines.Select(x => x.Kind));
      Assert.Equal(530.13m, statement.Total);
   }

   [Fact]
   public void Dates_with_the_month_by_name_are_understood()
   {
      var statement = StatementParser.Parse("12 MAR SUPERMERCADO CENTRAL R$ 345,10\n3 de fevereiro de 2026 FARMACIA POPULAR 18,00\nSALDO ANTERIOR 900,00", March);

      Assert.Equal([new DateOnly(2026, 3, 12), new DateOnly(2026, 2, 3)], statement.Lines.Select(x => x.Date));
      Assert.Equal([345.10m, 18m], statement.Lines.Select(x => x.Amount));
      Assert.Equal(1, statement.Skipped);
   }

   [Fact]
   public void A_card_export_in_csv_is_read_by_its_header()
   {
      const string csv = """
         date,title,amount
         2026-02-05,Padaria Estrela,23.90
         2026-02-07,Loja do Bairro - Parcela 3/10,150.00
         2026-02-08,Pagamento recebido,-2000.00
         2026-02-10,"Estorno, Loja do Bairro",-50.00
         """;

      var statement = StatementParser.Parse(csv, March);

      Assert.Equal("csv", statement.Format);
      Assert.Equal(0, statement.Skipped);
      Assert.Equal(["purchase", "purchase", "payment", "refund"], statement.Lines.Select(x => x.Kind));
      Assert.Equal(("Loja do Bairro", new StatementInstallment(3, 10)), (statement.Lines[1].Description, statement.Lines[1].Installment));
      Assert.Equal("Estorno, Loja do Bairro", statement.Lines[3].Description);
      Assert.Equal(123.90m, statement.Total);
   }

   [Fact]
   public void A_bank_export_lists_money_out_as_negative_and_still_ends_with_charges_positive()
   {
      const string csv = """
         Extrato de conta corrente
         Data;Histórico;Documento;Valor
         05/02/2026;COMPRA CARTAO PADARIA;001;-23,90
         06/02/2026;PIX RECEBIDO JOAO;002;500,00
         07/02/2026;CONTA DE LUZ;003;-1.180,45
         """;

      var statement = StatementParser.Parse(csv, March);

      Assert.Equal([23.90m, -500m, 1180.45m], statement.Lines.Select(x => x.Amount));
      Assert.Equal(["COMPRA CARTAO PADARIA", "PIX RECEBIDO JOAO", "CONTA DE LUZ"], statement.Lines.Select(x => x.Description));
      Assert.Equal(["purchase", "refund", "purchase"], statement.Lines.Select(x => x.Kind));
   }

   [Fact]
   public void A_table_without_header_is_read_by_what_each_column_holds()
   {
      var statement = StatementParser.Parse("05/02/2026\tPADARIA ESTRELA\t23,90\n06/02/2026\tPOSTO DA ESQUINA\t200,00\n", March);

      Assert.Equal("csv", statement.Format);
      Assert.Equal([("PADARIA ESTRELA", 23.90m), ("POSTO DA ESQUINA", 200m)], statement.Lines.Select(x => (x.Description, x.Amount)));
   }

   [Fact]
   public void Ofx_transactions_are_read_with_the_sign_of_a_charge()
   {
      const string ofx = """
         OFXHEADER:100
         <OFX><BANKMSGSRSV1><STMTTRNRS><STMTRS><BANKTRANLIST>
         <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>20260205120000[-3:BRT]<TRNAMT>-23.90<FITID>1<MEMO>PADARIA ESTRELA</STMTTRN>
         <STMTTRN>
         <TRNTYPE>CREDIT
         <DTPOSTED>20260210
         <TRNAMT>50.00
         <FITID>2
         <NAME>ESTORNO LOJA &amp; CIA
         </STMTTRN>
         <STMTTRN><TRNTYPE>DEBIT<DTPOSTED>nada<TRNAMT>-1.00<MEMO>SEM DATA</STMTTRN>
         </BANKTRANLIST></STMTRS></STMTTRNRS></BANKMSGSRSV1></OFX>
         """;

      var statement = StatementParser.Parse(ofx, March);

      Assert.Equal("ofx", statement.Format);
      Assert.Equal(1, statement.Skipped);
      Assert.Equal(
      [
         new StatementLine(new DateOnly(2026, 2, 5), "PADARIA ESTRELA", 23.90m, "purchase"),
         new StatementLine(new DateOnly(2026, 2, 10), "ESTORNO LOJA & CIA", -50m, "refund")
      ], statement.Lines);
   }

   [Theory]
   [InlineData("1.234,56", 1234.56)]
   [InlineData("1,234.56", 1234.56)]
   [InlineData("12,50-", -12.5)]
   [InlineData("(12,50)", -12.5)]
   [InlineData("-R$ 12,50", -12.5)]
   [InlineData("R$ 1.000", 1000)]
   [InlineData("1.000,00 CR", -1000)]
   [InlineData("12.5", 12.5)]
   [InlineData("+7", 7)]
   public void Amounts_are_read_in_both_conventions(string text, double expected)
   {
      Assert.True(StatementParser.TryAmount(text, out var amount));
      Assert.Equal((decimal)expected, amount);
   }

   [Theory]
   [InlineData("")]
   [InlineData("abc")]
   [InlineData("12/03")]
   [InlineData("1.2.3,4,5x")]
   public void What_is_not_an_amount_is_refused(string text) => Assert.False(StatementParser.TryAmount(text, out _));

   [Theory]
   [InlineData("05/02", 2026, 2, 5)]
   [InlineData("28/11", 2025, 11, 28)]
   [InlineData("05/02/26", 2026, 2, 5)]
   [InlineData("05.02.2024", 2024, 2, 5)]
   [InlineData("2026-02-05", 2026, 2, 5)]
   [InlineData("12 mar", 2026, 3, 12)]
   [InlineData("5 de fevereiro de 2026", 2026, 2, 5)]
   public void Dates_are_read_and_get_the_year_of_the_statement(string text, int year, int month, int day)
   {
      Assert.True(StatementParser.TryDate(text, March, out var date));
      Assert.Equal(new DateOnly(year, month, day), date);
   }

   [Theory]
   [InlineData("31/02")]
   [InlineData("12 xyz")]
   [InlineData("23,90")]
   public void What_is_not_a_date_is_refused(string text) => Assert.False(StatementParser.TryDate(text, March, out _));

   [Theory]
   [InlineData("LOJA PARC 2/6", "LOJA", 2, 6)]
   [InlineData("LOJA (2 de 6)", "LOJA", 2, 6)]
   [InlineData("LOJA 02/06", "LOJA", 2, 6)]
   public void The_installment_is_taken_out_of_the_description(string text, string description, int number, int total) =>
      Assert.Equal((description, new StatementInstallment(number, total)), StatementParser.SplitInstallment(text));

   [Theory]
   [InlineData("LOJA 24/7")]
   [InlineData("LOJA 7/1")]
   [InlineData("POSTO KM 12")]
   public void What_is_not_an_installment_stays_in_the_description(string text) =>
      Assert.Equal((text, null), StatementParser.SplitInstallment(text));

   [Fact]
   public void Descriptions_are_compared_the_way_a_person_reads_them()
   {
      Assert.Equal("PADARIA ESTRELA SAO PAULO", StatementText.Key("MP *Padaria Estrela 0123 São Paulo BR"));
      Assert.Equal(0.9m, StatementText.Similarity("MP *PADARIA ESTRELA 0123 SAO PAULO BR", "Padaria Estrela"));
      Assert.Equal(1m, StatementText.Similarity("CONTA DE CELULAR", "Conta de celular"));
      Assert.True(StatementText.Similarity("PAG*PADARIAESTRELA", "Padaria Estrela") >= StatementMatcher.SameThing);
      Assert.Equal(0m, StatementText.Similarity("POSTO DA ESQUINA", "Farmácia Popular"));
      Assert.Equal(0m, StatementText.Similarity("0123 4567", "Padaria"));
   }
}

public class StatementMatcherTests
{
   private static StatementLine Line(string description, decimal amount, string kind = "purchase") => new(new DateOnly(2026, 2, 5), description, amount, kind);
   private static LedgerCandidate Expense(long id, string text, decimal value) => new(id, CashFlow.Domain.EntryType.Expense, value, text);

   [Fact]
   public void Lines_pair_with_entries_of_the_same_amount_and_the_most_similar_description()
   {
      var matches = StatementMatcher.Match(
         [Line("PADARIA ESTRELA 0123", 30m), Line("POSTO DA ESQUINA", 30m), Line("LIVRARIA EXEMPLO", 60m), Line("PAGAMENTO EFETUADO", -500m, "payment")],
         [Expense(1, "Posto da Esquina", 30m), Expense(2, "Padaria Estrela", 30m), Expense(3, "Academia", 99m)]);

      Assert.Equal([("matched", (long?)2), ("matched", 1), ("new", null), ("ignored", null)], matches.Select(x => (x.Status, x.EntryId)));
      Assert.All(matches.Take(2), x => Assert.False(x.ValueDiffers));
   }

   [Fact]
   public void An_entry_is_taken_only_once()
   {
      var matches = StatementMatcher.Match([Line("UBER TRIP", 25m), Line("UBER TRIP", 25m)], [Expense(1, "Uber", 25m)]);

      Assert.Equal([("matched", (long?)1), ("new", null)], matches.Select(x => (x.Status, x.EntryId)));
   }

   [Fact]
   public void The_same_amount_is_enough_when_there_is_no_other_choice()
   {
      var matches = StatementMatcher.Match([Line("EC *XPTO 9981", 42m)], [Expense(7, "Presente da Bia", 42m)]);

      Assert.Equal(("matched", (long?)7, 0m), (matches[0].Status, matches[0].EntryId, matches[0].Similarity));
   }

   [Fact]
   public void More_entries_than_lines_with_nothing_telling_them_apart_is_left_to_the_person()
   {
      var matches = StatementMatcher.Match([Line("EC *XPTO 9981", 42m)], [Expense(7, "Presente da Bia", 42m), Expense(8, "Farmácia", 42m)]);

      Assert.Equal("ambiguous", matches[0].Status);
      Assert.Null(matches[0].EntryId);
      Assert.Equal([7L, 8L], matches[0].Candidates!.Select(x => x.EntryId));
   }

   [Fact]
   public void A_bill_that_came_with_another_amount_is_recognised_by_its_description()
   {
      var matches = StatementMatcher.Match(
         [Line("CONTA DE LUZ ENERGIA", 187.30m), Line("MERCADO BOM PRECO", 310m)],
         [Expense(1, "Conta de luz energia", 180m), Expense(2, "Mercado Central", 290m)]);

      Assert.Equal(("matched", (long?)1, true), (matches[0].Status, matches[0].EntryId, matches[0].ValueDiffers));
      // Half the words in common is not enough to change the amount of an entry.
      Assert.Equal("new", matches[1].Status);
   }

   [Fact]
   public void A_refund_never_pairs_with_an_expense()
   {
      var matches = StatementMatcher.Match([Line("ESTORNO LOJA", -50m, "refund")], [Expense(1, "Loja", 50m)]);

      Assert.Equal("new", matches[0].Status);
   }

   [Fact]
   public void What_was_learned_from_a_previous_statement_counts_as_the_same_description()
   {
      var matches = StatementMatcher.Match(
         [Line("SUPERM XYZ 99", 80m)],
         [Expense(1, "Farmácia", 80m), Expense(2, "Mercado", 80m)],
         (line, text) => line.Description.StartsWith("SUPERM") && text == "Mercado" ? 1m : null);

      Assert.Equal(("matched", (long?)2, 1m), (matches[0].Status, matches[0].EntryId, matches[0].Similarity));
   }
}
