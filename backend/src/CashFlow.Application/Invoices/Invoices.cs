using CashFlow.Application.Abstractions;
using CashFlow.Application.Common;
using CashFlow.Application.Entries;
using CashFlow.Application.Ledger;
using CashFlow.Application.Transfers;
using CashFlow.Domain;
using CashFlow.Domain.Ledger;
using Microsoft.EntityFrameworkCore;

namespace CashFlow.Application.Invoices;

public sealed record InvoiceDto(
   long AccountId, string AccountText, int Year, int Month,
   DateOnly ClosingDate, bool ClosingEstimated, DateOnly DueDate,
   decimal Total, decimal Paid, decimal Open, int EntryCount, int PendingCount, string Status, bool Overdue,
   IReadOnlyList<EntryDto>? Entries = null, IReadOnlyList<InvoicePaymentDto>? Payments = null);

public sealed record InvoicePaymentDto(string TransferId, DateOnly Date, long FromAccountId, string FromAccountText, decimal Value);

public sealed record ListInvoicesQuery(long AccountId, int? Year = null) : IQuery<IReadOnlyList<InvoiceDto>>;

public sealed record GetInvoiceQuery(long AccountId, int Year, int Month) : IQuery<InvoiceDto>;

[RequireRole(WorkspaceRole.Editor)]
public sealed record PayInvoiceCommand(long AccountId, int Year, int Month, long FromAccountId, decimal? Amount = null, DateOnly? Date = null)
   : ICommand<InvoiceDto>;

public readonly record struct InvoiceCycle(DateOnly ClosingDate, bool ClosingEstimated, DateOnly DueDate, DateOnly NextClosingDate)
{
   public const int TypicalDaysBetweenClosingAndDue = 10;

   public DateOnly PaymentsFrom => ClosingDate.AddDays(1);
   public DateOnly PaymentsUntil => NextClosingDate;

   public bool Covers(DateOnly date) => date >= PaymentsFrom && date <= PaymentsUntil;

   public static InvoiceCycle Of(int year, int month, short dueDay, short? closingDay)
   {
      var next = new DateOnly(year, month, 1).AddMonths(1);
      var (closing, estimated) = Closing(year, month, dueDay, closingDay);
      return new InvoiceCycle(closing, estimated, Day(year, month, dueDay), Closing(next.Year, next.Month, dueDay, closingDay).Date);
   }

   private static (DateOnly Date, bool Estimated) Closing(int year, int month, short dueDay, short? closingDay)
   {
      var due = Day(year, month, dueDay);
      if (closingDay is null) return (due.AddDays(-TypicalDaysBetweenClosingAndDue), true);
      if (closingDay < dueDay) return (Day(year, month, closingDay.Value), false);
      var previous = new DateOnly(year, month, 1).AddMonths(-1);
      return (Day(previous.Year, previous.Month, closingDay.Value), false);
   }

   private static DateOnly Day(int year, int month, int day) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
}

public sealed class InvoiceReader(IAppDbContext db, EntryMapper mapper, Lookups lookups, DateConvention dates)
{
   public async Task<Account> CardAsync(long accountId, CancellationToken ct)
   {
      var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.AccountID == accountId, ct) ?? throw Errors.NotFound("Conta");
      if (account.Kind != AccountType.CreditCard || account.DueDay is null)
         throw Errors.Validation("accountId", "Esta conta não é um cartão de crédito.");
      return account;
   }

   public static InvoiceCycle CycleOf(Account card, int year, int month)
   {
      DateConvention.Month(year, month);
      return InvoiceCycle.Of(year, month, card.DueDay!.Value, card.ClosingDay);
   }

   public IQueryable<Entry> EntriesOf(long accountId, int year, int month)
   {
      var (start, end) = DateConvention.Month(year, month);
      return db.Entries.WithoutTransfers().Where(x => x.AccountID == accountId && x.DueDate >= start && x.DueDate < end);
   }

   public async Task<InvoiceDto> DetailAsync(Account card, int year, int month, CancellationToken ct)
   {
      var cycle = CycleOf(card, year, month);
      var entries = await EntriesOf(card.AccountID, year, month).AsNoTracking().OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToListAsync(ct);
      var legs = await TransfersAsync(card.AccountID, cycle.PaymentsFrom, cycle.PaymentsUntil, ct);

      var transferIds = legs.Select(x => x.TransferID!).Distinct().ToList();
      var counterparts = await db.Entries.AsNoTracking()
         .Where(x => x.TransferID != null && transferIds.Contains(x.TransferID) && x.AccountID != card.AccountID)
         .ToListAsync(ct);
      var accounts = await lookups.AccountsAsync(ct);
      var received = legs.Where(x => x.Kind == EntryType.Income).OrderBy(x => x.DueDate).ToList();
      var payments = received.Select(leg =>
      {
         var from = counterparts.FirstOrDefault(x => x.TransferID == leg.TransferID)?.AccountID ?? 0;
         return new InvoicePaymentDto(leg.TransferID!, DateConvention.ToDate(leg.DueDate), from, accounts.GetValueOrDefault(from)?.Text ?? string.Empty, leg.EntryValue);
      }).ToList();

      var lines = entries.Concat(legs.Where(x => x.Kind == EntryType.Expense)).OrderBy(x => x.DueDate).ThenBy(x => x.EntryID).ToList();

      return Summarize(card, year, month, cycle, -lines.Sum(x => x.SignedValue), received.Sum(x => x.EntryValue), lines.Count, lines.Count(x => !x.Paid))
         with { Entries = await mapper.MapAsync(lines, ct), Payments = payments };
   }

   public async Task<IReadOnlyList<InvoiceDto>> ListAsync(Account card, int year, CancellationToken ct)
   {
      var start = new DateTime(year, 1, 1);
      var months = await db.Entries.WithoutTransfers()
         .Where(x => x.AccountID == card.AccountID && x.DueDate >= start && x.DueDate < start.AddYears(1))
         .GroupBy(x => x.DueDate.Month)
         .Select(g => new
         {
            Month = g.Key,
            Total = g.Sum(x => x.Type == (short)EntryType.Expense ? x.EntryValue : -x.EntryValue),
            Count = g.Count(),
            Pending = g.Sum(x => x.Paid ? 0 : 1)
         })
         .ToDictionaryAsync(x => x.Month, ct);

      var cycles = Enumerable.Range(1, 12).ToDictionary(month => month, month => CycleOf(card, year, month));
      var legs = await TransfersAsync(card.AccountID, cycles[1].PaymentsFrom, cycles[12].PaymentsUntil, ct);

      var invoices = new List<InvoiceDto>();
      foreach (var (month, cycle) in cycles)
      {
         var moved = legs.Where(x => cycle.Covers(DateConvention.ToDate(x.DueDate))).ToList();
         var purchases = months.GetValueOrDefault(month);
         if (purchases is null && moved.Count == 0) continue;
         var charged = moved.Where(x => x.Kind == EntryType.Expense).ToList();
         var paid = moved.Where(x => x.Kind == EntryType.Income).Sum(x => x.EntryValue);
         invoices.Add(Summarize(
            card, year, month, cycle, (purchases?.Total ?? 0) + charged.Sum(x => x.EntryValue), paid,
            (purchases?.Count ?? 0) + charged.Count, (purchases?.Pending ?? 0) + charged.Count(x => !x.Paid)));
      }
      return invoices;
   }

   private Task<List<Entry>> TransfersAsync(long accountId, DateOnly from, DateOnly until, CancellationToken ct)
   {
      var start = from.ToDateTime(TimeOnly.MinValue);
      var end = until.AddDays(1).ToDateTime(TimeOnly.MinValue);
      return db.Entries.AsNoTracking()
         .Where(x => x.AccountID == accountId && x.TransferID != null && x.TransferID != "" && x.DueDate >= start && x.DueDate < end)
         .ToListAsync(ct);
   }

   private InvoiceDto Summarize(Account card, int year, int month, InvoiceCycle cycle, decimal total, decimal paid, int count, int pending)
   {
      var open = Math.Max(total - paid, 0);
      var status = count == 0 && paid == 0 ? "empty"
         : open == 0 ? "paid"
         : paid > 0 ? "partial"
         : "open";
      return new InvoiceDto(
         card.AccountID, card.Text, year, month, cycle.ClosingDate, cycle.ClosingEstimated, cycle.DueDate,
         total, paid, open, count, pending, status, Overdue: open > 0 && cycle.DueDate < dates.Today);
   }
}

internal sealed class ListInvoicesHandler(InvoiceReader invoices, DateConvention dates) : IRequestHandler<ListInvoicesQuery, IReadOnlyList<InvoiceDto>>
{
   public async Task<IReadOnlyList<InvoiceDto>> Handle(ListInvoicesQuery request, CancellationToken ct)
   {
      var year = request.Year ?? dates.Today.Year;
      DateConvention.Month(year, 1);
      return await invoices.ListAsync(await invoices.CardAsync(request.AccountId, ct), year, ct);
   }
}

internal sealed class GetInvoiceHandler(InvoiceReader invoices) : IRequestHandler<GetInvoiceQuery, InvoiceDto>
{
   public async Task<InvoiceDto> Handle(GetInvoiceQuery request, CancellationToken ct) =>
      await invoices.DetailAsync(await invoices.CardAsync(request.AccountId, ct), request.Year, request.Month, ct);
}

internal sealed class PayInvoiceHandler(InvoiceReader invoices, TransferLegs legs, AuditTrail audit, DateConvention dates)
   : IRequestHandler<PayInvoiceCommand, InvoiceDto>
{
   public async Task<InvoiceDto> Handle(PayInvoiceCommand request, CancellationToken ct)
   {
      var card = await invoices.CardAsync(request.AccountId, ct);
      var cycle = InvoiceReader.CycleOf(card, request.Year, request.Month);
      var invoice = await invoices.DetailAsync(card, request.Year, request.Month, ct);

      var amount = request.Amount ?? invoice.Open;
      if (amount <= 0) throw Errors.Validation("amount", "Esta fatura não tem valor em aberto.");
      var date = request.Date ?? (cycle.Covers(dates.Today) ? dates.Today : cycle.DueDate);
      if (!cycle.Covers(date))
         throw Errors.Validation("date", "Para contar nesta fatura, o pagamento deve ficar entre {0} e {1}.",
            cycle.PaymentsFrom.ToString("d", System.Globalization.CultureInfo.CurrentUICulture), cycle.PaymentsUntil.ToString("d", System.Globalization.CultureInfo.CurrentUICulture));

      var transfer = await legs.OpenAsync(new TransferInput(request.FromAccountId, card.AccountID, amount, date), ct);
      audit.Record("invoice.pay", transfer.Expense.TransferID, $"{transfer.From.Text} → {card.Text} · {Loc.Money(amount)}");
      return await invoices.DetailAsync(card, request.Year, request.Month, ct);
   }
}
