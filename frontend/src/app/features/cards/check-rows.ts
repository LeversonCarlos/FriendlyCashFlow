import {
  ReconciledLine,
  StatementDecision,
  StatementLine,
  StatementReconciliation,
} from '../../core/api/cards.api';
import { Entry, EntryType } from '../../core/api/models';

export interface Standing {
  text: string;
  value: number;
  categoryId: number | null;
  paid: boolean;
}

export interface CheckRow {
  key: string;
  type: EntryType;
  line: StatementLine | null;
  entry: Entry | null;
  after: Standing | null;
  suggested: Standing | null;
  candidates: Entry[];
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
        paid: true,
      }
    : suggested;
  return {
    key: `line-${item.index}`,
    type: line.amount < 0 ? 'income' : 'expense',
    line,
    entry,
    after: owner ? null : after,
    suggested,
    candidates,
    owner: owner ? { card: owner.accountText, recorded: !!item.entry } : null,
  };
}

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

export function choicesOf(row: CheckRow, rows: readonly CheckRow[]): Entry[] {
  const others = new Set(
    rows.filter((other) => other.line && other !== row).map((other) => other.entry?.id),
  );
  return row.candidates.filter((entry) => !others.has(entry.id));
}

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

export function decisionOf(row: CheckRow): StatementDecision | null {
  const { line, entry, after, type } = row;
  const card = line?.card ? { card: line.card } : {};
  const said = line ? { statementText: line.description, statementDate: line.date, ...card } : {};
  if (!entry) {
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
    categoryId: changes.has('categoryId') ? (after.categoryId ?? 0) : undefined,
    paid: after.paid,
  };
}
