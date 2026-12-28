using CashFlow.Application.Import;

namespace CashFlow.UnitTests.Application;

public class CsvTests
{
   private static List<string[]> Read(string text) => [.. Csv.Read(new StringReader(text))];

   [Fact]
   public void Plain_fields_are_split_by_commas_and_lines()
   {
      var rows = Read("a,b,c\r\n1,2,3\n");
      Assert.Equal([["a", "b", "c"], ["1", "2", "3"]], rows);
   }

   [Fact]
   public void Quoted_fields_may_hold_commas_quotes_and_line_breaks()
   {
      var rows = Read("text,value\n\"Revista \"\"Batman, Ano Um\"\"\",10\n\"duas\nlinhas\",20");
      Assert.Equal("Revista \"Batman, Ano Um\"", rows[1][0]);
      Assert.Equal("duas\nlinhas", rows[2][0]);
      Assert.Equal("20", rows[2][1]);
   }

   [Fact]
   public void Empty_fields_and_a_missing_final_line_break_are_kept()
   {
      var rows = Read("a,,c\n,,");
      Assert.Equal(["a", "", "c"], rows[0]);
      Assert.Equal(["", "", ""], rows[1]);
   }

   [Fact]
   public void An_empty_file_has_no_rows() => Assert.Empty(Read(string.Empty));

   [Theory]
   [InlineData("simples")]
   [InlineData("com, vírgula")]
   [InlineData("com \"aspas\"")]
   [InlineData("com\nquebra")]
   public void What_is_escaped_is_read_back_identically(string value) =>
      Assert.Equal(value, Read(Csv.Escape(value) + ",x")[0][0]);

   [Fact]
   public void A_missing_value_is_written_as_the_database_tools_do() => Assert.Equal("NULL", Csv.Escape(null));
}
