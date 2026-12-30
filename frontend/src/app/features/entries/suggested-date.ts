import { IsoDate } from '../../core/api/models';
import {
  YearMonth,
  addDays,
  addMonths,
  firstDay,
  lastDay,
  monthOf,
  today,
} from '../../core/format/dates';

/** The two days of the month a credit card lives by; the closing one may not be known. */
export interface CardDays {
  dueDay: number;
  closingDay?: number | null;
}

/** Without a closing day, an invoice is taken to close this long before it is due, as the server does. */
const TYPICAL_DAYS_BETWEEN_CLOSING_AND_DUE = 10;

/** A day of a month, or the last one the month has when it is shorter than that. */
function dayOf(month: YearMonth, day: number): IsoDate {
  const last = lastDay(month);
  return `${last.slice(0, 8)}${String(Math.min(day, Number(last.slice(8)))).padStart(2, '0')}`;
}

/** The day the invoice of a month is due. */
export const invoiceDue = (card: CardDays, month: YearMonth): IsoDate => dayOf(month, card.dueDay);

function invoiceClosing(card: CardDays, month: YearMonth): IsoDate {
  if (card.closingDay == null) {
    return addDays(invoiceDue(card, month), -TYPICAL_DAYS_BETWEEN_CLOSING_AND_DUE);
  }
  // An invoice closes before it is due: on the closing day of the same month, or of the month before.
  return card.closingDay < card.dueDay
    ? dayOf(month, card.closingDay)
    : dayOf(addMonths(month, -1), card.closingDay);
}

/** When a purchase made on a day is due: with the first invoice that has not closed yet. */
export function nextInvoiceDue(card: CardDays, on: IsoDate): IsoDate {
  let month = monthOf(on);
  while (on > invoiceClosing(card, month)) month = addMonths(month, 1);
  return invoiceDue(card, month);
}

/**
 * The day a new entry opens on, from what the screen is showing. A screen that has the current
 * month in view means now: today, or the next invoice of a card. Another period means that
 * period: its first day when it is still to come, its last when it is gone, and for a card the
 * invoice of that month.
 */
export function suggestedDate(
  range: { from: IsoDate; to: IsoDate } | null | undefined,
  card: CardDays | null,
  now: IsoDate = today(),
): IsoDate {
  const thisMonth = monthOf(now);
  if (!range || (range.from <= lastDay(thisMonth) && range.to >= firstDay(thisMonth))) {
    return card ? nextInvoiceDue(card, now) : now;
  }
  const ahead = range.from > now;
  if (card) return invoiceDue(card, monthOf(ahead ? range.from : range.to));
  return ahead ? range.from : range.to;
}

/**
 * The day an entry ticked as settled is taken to have been settled. Entries are mostly written
 * down after the fact, so a due date that is gone is that day; one still to come is being
 * settled ahead of time, today.
 */
export function suggestedPayDate(dueDate: IsoDate | null, now: IsoDate = today()): IsoDate {
  return dueDate && dueDate < now ? dueDate : now;
}
