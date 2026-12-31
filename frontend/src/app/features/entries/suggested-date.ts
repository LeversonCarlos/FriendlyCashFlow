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

export interface CardDays {
  dueDay: number;
  closingDay?: number | null;
}

const TYPICAL_DAYS_BETWEEN_CLOSING_AND_DUE = 10;

function dayOf(month: YearMonth, day: number): IsoDate {
  const last = lastDay(month);
  return `${last.slice(0, 8)}${String(Math.min(day, Number(last.slice(8)))).padStart(2, '0')}`;
}

export const invoiceDue = (card: CardDays, month: YearMonth): IsoDate => dayOf(month, card.dueDay);

function invoiceClosing(card: CardDays, month: YearMonth): IsoDate {
  if (card.closingDay == null) {
    return addDays(invoiceDue(card, month), -TYPICAL_DAYS_BETWEEN_CLOSING_AND_DUE);
  }
  return card.closingDay < card.dueDay
    ? dayOf(month, card.closingDay)
    : dayOf(addMonths(month, -1), card.closingDay);
}

export function nextInvoiceDue(card: CardDays, on: IsoDate): IsoDate {
  let month = monthOf(on);
  while (on > invoiceClosing(card, month)) month = addMonths(month, 1);
  return invoiceDue(card, month);
}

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

export function suggestedPayDate(dueDate: IsoDate | null, now: IsoDate = today()): IsoDate {
  return dueDate && dueDate < now ? dueDate : now;
}
