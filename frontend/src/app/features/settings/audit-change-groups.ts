/** A changed record with its two states already in the words the person reads. */
export interface ReadChange {
  id: number;
  entity: 'entry' | 'recurrence' | 'budget';
  entityId: number;
  kind: 'created' | 'updated' | 'removed';
  undone: boolean;
  restoredAs?: number;
  before: Record<string, string>;
  after: Record<string, string>;
}

/** What a field shows: its value, and the one it replaced when the change touched it. */
export interface Cell {
  field: string;
  /** Empty when the change left the field alone, and when the field had nothing in it. */
  before: string;
  value: string;
  changed: boolean;
}

export interface Line {
  change: ReadChange;
  /** One per column of the group, in the same order. */
  cells: Cell[];
}

/** The records of one kind that a change touched the same way: one line each. */
export interface ChangeGroup {
  entity: ReadChange['entity'];
  kind: ReadChange['kind'];
  /** What every line has in common, said once. */
  shared: Cell[];
  /** The fields that differ from one line to the next. */
  columns: string[];
  lines: Line[];
  /** Some line was undone or brought back under another number. */
  marked: boolean;
}

/** The order the fields are read in; the figure closes the line, as it does on every list. */
const ORDER = [
  'text',
  'category',
  'account',
  'type',
  'dueDate',
  'paid',
  'payDate',
  'count',
  'initialDate',
  'value',
];

/** What tells one record from another, shown on a changed line even when it stayed the same. */
const IDENTITY: Record<ReadChange['entity'], string[]> = {
  entry: ['text', 'value'],
  recurrence: ['account', 'value'],
  budget: [],
};

/** A field the order does not know goes last. */
const position = (field: string) => (ORDER.includes(field) ? ORDER.indexOf(field) : ORDER.length);

function cell(change: ReadChange, field: string): Cell {
  const before = change.before[field] ?? '';
  const after = change.after[field] ?? '';
  if (change.kind === 'removed') return { field, before: '', value: before, changed: false };
  const changed = change.kind === 'updated' && before !== after;
  return { field, before: changed ? before : '', value: after, changed };
}

function group(changes: ReadChange[]): ChangeGroup {
  const { entity, kind } = changes[0];
  const fields = [...new Set(changes.flatMap((x) => Object.keys({ ...x.before, ...x.after })))]
    .sort((a, b) => position(a) - position(b))
    .filter((field) => {
      const cells = changes.map((change) => cell(change, field));
      // A change is read by what it touched; the rest is there only to say which record it is.
      return kind === 'updated'
        ? IDENTITY[entity].includes(field) || cells.some((x) => x.changed)
        : cells.some((x) => x.value);
    });

  const same = (field: string) => {
    const first = cell(changes[0], field);
    return changes.every((change) => {
      const other = cell(change, field);
      return (
        other.before === first.before &&
        other.value === first.value &&
        other.changed === first.changed
      );
    });
  };
  const shared = changes.length > 1 ? fields.filter(same) : [];
  const columns = fields.filter((field) => !shared.includes(field));

  return {
    entity,
    kind,
    shared: shared.map((field) => cell(changes[0], field)),
    columns,
    lines: changes.map((change) => ({
      change,
      cells: columns.map((field) => cell(change, field)),
    })),
    marked: changes.some((change) => change.undone || !!change.restoredAs),
  };
}

/** The changes of one audit record, gathered by kind of record and by what happened to it. */
export function groupChanges(changes: ReadChange[]): ChangeGroup[] {
  const gathered = new Map<string, ReadChange[]>();
  for (const change of changes) {
    const key = `${change.entity}.${change.kind}`;
    gathered.set(key, [...(gathered.get(key) ?? []), change]);
  }
  return [...gathered.values()].map(group);
}
