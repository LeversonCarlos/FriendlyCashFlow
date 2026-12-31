import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import {
  AuditActorFilter,
  AuditApi,
  AuditFilter,
  AuditOperation,
  AuditRecord,
  Paged,
} from '../../core/api/audit.api';
import { Formatter } from '../../core/format/formatter';
import { DateRange, presetRange } from '../../core/format/ranges';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Viewport } from '../../core/viewport';
import { FilterLine } from '../../shared/filter-line';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { ChoiceFilter, injectChoices } from '../../shared/pickers/choice';
import { PeriodPicker } from '../../shared/period-picker';
import { AuditDetailDialog, UNDO_THIS } from './audit-detail-dialog';
import { AuditRecords, shortRound } from './audit-records';
import { AuditUndoDialog, UndoTarget } from './audit-undo-dialog';
import { AuditWords } from './audit-words';

type View = 'rounds' | 'records';

const PAGE_SIZE = 50;
/** A round opened in place shows this many records; a longer one is read in the records view. */
const ROUND_PREVIEW = 200;
const TYPING_PAUSE = 300;
const NOTHING: ReadonlySet<number> = new Set();
const DIALOG = { width: '760px' };

/** The first one, empty, stands for "anyone". */
const ACTORS: ('' | AuditActorFilter)[] = ['', 'person', 'token', 'system'];
/** The kinds of record the trail can be narrowed to, as the API names them. */
const ENTITIES = [
  'entry',
  'transfer',
  'invoice',
  'statement',
  'import',
  'budget',
  'recurrence',
  'account',
  'category',
  'member',
  'token',
  'workspace',
  'audit',
];

/**
 * Who changed what, people and agents alike, and the way back. The trail is read by round
 * (everything one sitting of a person or one run of an agent did) or record by record; a
 * round, or the records ticked, can be undone after seeing what the undo would do. Owners only.
 */
@Component({
  selector: 'fcf-audit-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    ChoiceFilter,
    MatButtonModule,
    MatTooltipModule,
    TranslocoDirective,
    AuditRecords,
    FilterLine,
    Icon,
    LoadState,
    PeriodPicker,
  ],
  templateUrl: './audit-section.html',
  styleUrl: './audit-section.scss',
})
export class AuditSection {
  private readonly api = inject(AuditApi);
  private readonly dialog = inject(MatDialog);
  private readonly notifier = inject(Notifier);
  private readonly viewport = inject(Viewport);
  protected readonly fmt = inject(Formatter);
  protected readonly words = inject(AuditWords);

  /** A link can point at one round: `?section=audit&operation=<id>`. */
  private readonly linked = inject(ActivatedRoute).snapshot.queryParamMap.get('operation') ?? '';

  private readonly choices = injectChoices();
  protected readonly actors = computed(() =>
    this.choices(ACTORS.map((actor) => [actor, 'audit.actors.' + (actor || 'anyone')] as const)),
  );
  protected readonly entities = computed(() =>
    this.choices<string>([
      ['', 'audit.anything'],
      ...ENTITIES.map((entity) => [entity, 'audit.entities.' + entity] as const),
    ]),
  );
  protected readonly short = shortRound;

  protected readonly view = signal<View>(this.linked ? 'records' : 'rounds');
  // A linked round may be older than the default period, so nothing is left out by date.
  protected readonly range = signal<DateRange>(presetRange(this.linked ? 'everything' : 'last6'));
  protected readonly actor = signal<'' | AuditActorFilter>('');
  protected readonly entity = signal('');
  protected readonly undoableOnly = signal(false);
  protected readonly typedRound = signal(this.linked);
  private readonly round = signal(this.linked);
  /** Bumped to fetch again after an undo. */
  private readonly revision = signal(0);

  /** What every list is narrowed by. Kind of record and round only exist record by record. */
  private readonly filter = computed<AuditFilter>(() => {
    const { from, to, preset } = this.range();
    const byRecord = this.view() === 'records';
    return {
      from: preset === 'everything' ? undefined : from,
      to: preset === 'everything' ? undefined : to,
      actor: this.actor() || undefined,
      undoable: this.undoableOnly() || undefined,
      entity: (byRecord && this.entity()) || undefined,
      operationId: (byRecord && this.round().trim()) || undefined,
    };
  });
  protected readonly filtered = computed(
    () =>
      this.range().preset !== 'last6' ||
      Object.entries(this.filter()).some(
        ([name, value]) => name !== 'from' && name !== 'to' && value !== undefined,
      ),
  );

  /** Some filter behind the button of a narrow window is on, and the button says so. */
  protected readonly narrowed = computed(() => {
    const { actor, undoable, entity, operationId } = this.filter();
    const period = this.viewport.phone() && this.range().preset !== 'last6';
    return !!(period || actor || undoable || entity || operationId);
  });

  protected readonly rounds = new Loadable<Paged<AuditOperation>>();
  protected readonly foundRounds = signal<AuditOperation[]>([]);
  protected readonly records = new Loadable<Paged<AuditRecord>>();
  protected readonly foundRecords = signal<AuditRecord[]>([]);
  protected readonly loadingMore = signal(false);

  /** The round opened in place, and its records. */
  protected readonly expanded = signal<string | null>(null);
  protected readonly roundRecords = new Loadable<Paged<AuditRecord>>();

  protected readonly selection = signal<ReadonlySet<number>>(NOTHING);
  protected readonly selectedCount = computed(() => this.selection().size);

  protected readonly total = computed(
    () => (this.view() === 'rounds' ? this.rounds.value() : this.records.value())?.total ?? 0,
  );
  protected readonly hasMore = computed(
    () =>
      (this.view() === 'rounds' ? this.foundRounds().length : this.foundRecords().length) <
      this.total(),
  );

  private typingTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    effect(() => {
      const view = this.view();
      const filter = this.filter();
      this.revision();
      untracked(() => {
        this.clearSelection();
        this.expanded.set(null);
        if (view === 'rounds') {
          void this.rounds
            .load(() => this.api.operations(filter, 1, PAGE_SIZE))
            .then(() => this.foundRounds.set(this.rounds.value()?.items ?? []));
        } else {
          void this.records
            .load(() => this.api.records(filter, 1, PAGE_SIZE))
            .then(() => this.foundRecords.set(this.records.value()?.items ?? []));
        }
      });
    });
  }

  protected reload(): void {
    this.revision.update((value) => value + 1);
  }

  /** The list follows what is typed, after a pause. */
  protected typeRound(text: string): void {
    this.typedRound.set(text);
    clearTimeout(this.typingTimer);
    this.typingTimer = setTimeout(() => this.round.set(text), TYPING_PAUSE);
  }

  /** Shows, record by record, everything one round did. */
  protected filterByRound(operationId: string): void {
    clearTimeout(this.typingTimer);
    this.typedRound.set(operationId);
    this.round.set(operationId);
    this.view.set('records');
  }

  protected clearFilters(): void {
    clearTimeout(this.typingTimer);
    this.range.set(presetRange('last6'));
    this.actor.set('');
    this.entity.set('');
    this.undoableOnly.set(false);
    this.typedRound.set('');
    this.round.set('');
  }

  protected async loadMore(): Promise<void> {
    this.loadingMore.set(true);
    try {
      if (this.view() === 'rounds') {
        const page = Math.floor(this.foundRounds().length / PAGE_SIZE) + 1;
        const next = await this.api.operations(this.filter(), page, PAGE_SIZE);
        this.foundRounds.update((current) => [...current, ...next.items]);
      } else {
        const page = Math.floor(this.foundRecords().length / PAGE_SIZE) + 1;
        const next = await this.api.records(this.filter(), page, PAGE_SIZE);
        this.foundRecords.update((current) => [...current, ...next.items]);
      }
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.loadingMore.set(false);
    }
  }

  /** Opens a round in place, or closes the one that is open. */
  protected toggle(round: AuditOperation): void {
    const opening = this.expanded() !== round.operationId;
    this.expanded.set(opening ? round.operationId : null);
    if (opening) this.loadRound(round.operationId);
  }

  protected loadRound(operationId: string): void {
    this.roundRecords.value.set(null);
    void this.roundRecords.load(() => this.api.records({ operationId }, 1, ROUND_PREVIEW));
  }

  protected async copy(operationId: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(operationId);
      this.notifier.done('audit.roundCopied');
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected clearSelection(): void {
    if (this.selection().size > 0) this.selection.set(NOTHING);
  }

  protected async detail(record: AuditRecord): Promise<void> {
    const answer = await firstValueFrom(
      this.dialog
        .open<AuditDetailDialog, AuditRecord, string>(AuditDetailDialog, {
          ...DIALOG,
          data: record,
        })
        .afterClosed(),
    );
    if (answer === UNDO_THIS) await this.undo({ ids: [record.id] });
  }

  protected undoSelected(): Promise<void> {
    return this.undo({ ids: [...this.selection()] });
  }

  /** The dialog rehearses the undo and only writes on confirmation; true means it was done. */
  protected async undo(target: UndoTarget): Promise<void> {
    const done = await firstValueFrom(
      this.dialog
        .open<AuditUndoDialog, UndoTarget, boolean>(AuditUndoDialog, { ...DIALOG, data: target })
        .afterClosed(),
    );
    // The dialog already told the other screens that the ledger changed; this one reads again.
    if (done) this.reload();
  }
}
