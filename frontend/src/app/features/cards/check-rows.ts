import {
  ReconciledLine,
  StatementDecision,
  StatementLine,
  StatementReconciliation,
} from '../../core/api/cards.api';
import { Entry, EntryType } from '../../core/api/models';

/** An entry as it is, or as it will be once the check is recorded. */
export interface Standing {
  text: string;
  value: number;
  categoryId: number | null;
  paid: boolean;
}

/** One line of the check: what the statement says, what the invoice has today and what it will have. */
export interface CheckRow {
  key: string;
  type: EntryType;
  /** Absent for an entry that the statement does not have. */
  line: StatementLine | null;
  /** The entry the line is. Absent when nobody recorded it yet. */
  entry: Entry | null;
  /** Absent when the entry leaves the invoice, or when the line is not to be recorded. */
  after: Standing | null;
  /** What the check suggested for a line nobody recorded: where its form starts. */
  suggested: Standing | null;
  /** For a line that could be several entries: all of them. */
  candidates: Entry[];
  /** For a line of another card that comes in the same invoice: which one, and whether it is recorded there. */
  owner: { card: string; recorded: boolean } | null;
}

export const SECTIONS = ['changed', 'new', 'removed', 'same', 'elsewhere'] as const;
export type Section = (typeof SECTIONS)[number];
export type StandingField = keyof Standing;

export const standingOf = (entry: Entry): Standing => ({
  text: entry.text,
  value: entry.value,
  categoryId: entry.categoryId ?? null,
  paid: entry.paid,
});

/** What the entry of a row will have different from today; everything, when there is no entry yet. */
export function changesOf({ entry, after }: CheckRow): ReadonlySet<StandingField> {
  if (!after) return new Set();
  const today = entry && standingOf(entry);
  const fields: StandingField[] = ['text', 'value', 'categoryId', 'paid'];
  return new Set(fields.filter((field) => today?.[field] !== after[field]));
}

export function sectionOf(row: CheckRow): Section {
  if (!row.entry) return row.after ? 'new' : row.owner ? 'elsewhere' : 'same';
  if (!row.after) return 'removed';
  return changesOf(row).size > 0 ? 'changed' : 'same';
}

/**
 * The rows of a check. Payments of the invoice are left out: they are transfers, not purchases.
 * A line that could be several entries takes the likeliest one, and the others are entries the
 * statement does not have, like any other.
 */
export function rowsOf(reconciliation: StatementReconciliation): CheckRow[] {
  const taken = new Set<number>();
  const rows = reconciliation.lines
    .filter((item) => item.status !== 'ignored')
    .map((item) => rowOf(item, taken));
  const doubtful = reconciliation.lines.flatMap((item) => item.candidates ?? []);
  const left = new Map(
    [...reconciliation.missing, ...doubtful.map((candidate) => candidate.entry)]
      .filter((entry) => !taken.has(entry.id))
      .map((entry) => [entry.id, entry]),
  );
  return [...rows, ...[...left.values()].map(unlisted)];
}

function rowOf(item: ReconciledLine, taken: Set<number>): CheckRow {
  const { line, changes, proposal, owner } = item;
  const candidates = (item.candidates ?? []).map((candidate) => candidate.entry);
  // The entry of another card is not one of this invoice.
  const own = owner ? undefined : item.entry;
  const entry = own ?? candidates.find((candidate) => !taken.has(candidate.id)) ?? null;
  if (entry) taken.add(entry.id);

  const suggested: Standing = {
    text: proposal?.text ?? line.description,
    value: proposal?.value ?? Math.abs(line.amount),
    categoryId: proposal?.categoryId ?? null,
    paid: true,
  };
  const after: Standing = entry
    ? {
        text: changes?.text ?? entry.text,
        value: changes?.value ?? entry.value,
        categoryId: changes?.categoryId ?? entry.categoryId ?? null,
        // What the statement has was charged: the entry is settled.
        paid: true,
      }
    : suggested;
  return {
    key: `line-${item.index}`,
    // On a card, money that comes back is a refund.
    type: line.amount < 0 ? 'income' : 'expense',
    line,
    entry,
    after: owner ? null : after,
    suggested,
    candidates,
    owner: owner ? { card: owner.accountText, recorded: !!item.entry } : null,
  };
}

/** An entry of the invoice that the statement does not have: it leaves, unless the person says otherwise. */
const unlisted = (entry: Entry): CheckRow => ({
  key: `entry-${entry.id}`,
  type: entry.type,
  line: null,
  entry,
  after: null,
  suggested: null,
  candidates: [],
  owner: null,
});

/** The entries a doubtful line can still be: its own and the ones no other line took. */
export function choicesOf(row: CheckRow, rows: readonly CheckRow[]): Entry[] {
  const others = new Set(
    rows.filter((other) => other.line && other !== row).map((other) => other.entry?.id),
  );
  return row.candidates.filter((entry) => !others.has(entry.id));
}

/**
 * Puts what the person decided for a row in place. When a doubtful line is said to be another
 * entry, that entry stops being one the statement does not have, and the previous one starts.
 */
export function decided(
  rows: readonly CheckRow[],
  row: CheckRow,
  entry: Entry | null,
  after: Standing | null,
): CheckRow[] {
  const next = rows.map((other) => (other === row ? { ...row, entry, after } : other));
  if (entry?.id === row.entry?.id) return next;
  const without = next.filter((other) => other.line || other.entry?.id !== entry?.id);
  return row.entry ? [...without, unlisted(row.entry)] : without;
}

/** What is sent for a row; nothing for an entry outside the statement that stays as it is. */
export function decisionOf(row: CheckRow): StatementDecision | null {
  const { line, entry, after, type } = row;
  // What the description of the statement turned out to be is remembered even when nothing changes.
  const card = line?.card ? { card: line.card } : {};
  const said = line ? { statementText: line.description, statementDate: line.date, ...card } : {};
  if (!entry) {
    // The digits of a line left out count too: they are of this card only when most of theirs is.
    if (!after) return line?.card ? { action: 'ignore', ...card } : null;
    return {
      action: 'create',
      ...said,
      type,
      text: after.text,
      value: after.value,
      categoryId: after.categoryId ?? undefined,
      paid: after.paid,
    };
  }

  if (!after) return { action: 'remove', entryId: entry.id };
  const changes = changesOf(row);
  if (changes.size === 0) return line ? { action: 'ignore', entryId: entry.id, ...said } : null;
  if (changes.size === 1 && changes.has('paid') && after.paid) {
    return { action: 'settle', entryId: entry.id, ...said };
  }
  return {
    action: 'update',
    entryId: entry.id,
    ...said,
    text: changes.has('text') ? after.text : undefined,
    value: changes.has('value') ? after.value : undefined,
    // Zero is how the API is told to leave the entry without a category.
    categoryId: changes.has('categoryId') ? (after.categoryId ?? 0) : undefined,
    paid: after.paid,
  };
}
