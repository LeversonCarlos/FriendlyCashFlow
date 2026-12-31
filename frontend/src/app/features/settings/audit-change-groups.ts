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

export interface Cell {
  field: string;
  before: string;
  value: string;
  changed: boolean;
}

export interface Line {
  change: ReadChange;
  cells: Cell[];
}

export interface ChangeGroup {
  entity: ReadChange['entity'];
  kind: ReadChange['kind'];
  shared: Cell[];
  columns: string[];
  lines: Line[];
  marked: boolean;
}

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

const IDENTITY: Record<ReadChange['entity'], string[]> = {
  entry: ['text', 'value'],
  recurrence: ['account', 'value'],
  budget: [],
};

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

export function groupChanges(changes: ReadChange[]): ChangeGroup[] {
  const gathered = new Map<string, ReadChange[]>();
  for (const change of changes) {
    const key = `${change.entity}.${change.kind}`;
    gathered.set(key, [...(gathered.get(key) ?? []), change]);
  }
  return [...gathered.values()].map(group);
}
