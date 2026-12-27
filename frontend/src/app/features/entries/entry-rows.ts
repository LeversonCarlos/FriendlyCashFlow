import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  model,
  output,
} from '@angular/core';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { Entry } from '../../core/api/models';
import { Formatter } from '../../core/format/formatter';
import { Icon } from '../../shared/icon';

interface DayGroup {
  date: string;
  entries: Entry[];
}

/**
 * Entries as the lines of a statement. Each line can be ticked for a bulk change, settled with
 * one click on its mark, or opened. Holding Shift while ticking takes every line in between.
 */
@Component({
  selector: 'fcf-entry-rows',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatTooltipModule, TranslocoDirective, Icon],
  templateUrl: './entry-rows.html',
  styleUrl: './entry-rows.scss',
})
export class EntryRows {
  protected readonly fmt = inject(Formatter);

  readonly entries = input.required<Entry[]>();
  /** Ids of the ticked lines. */
  readonly selection = model.required<ReadonlySet<number>>();
  /** Groups the lines under the day they fall on; turn off when they are not ordered by date. */
  readonly byDay = input(true);
  readonly showBalance = input(false);
  readonly showAccount = input(true);
  readonly showYear = input(false);
  readonly readOnly = input(false);

  readonly opened = output<Entry>();
  readonly settled = output<Entry>();

  protected readonly groups = computed<DayGroup[]>(() => {
    if (!this.byDay()) return [{ date: '', entries: this.entries() }];
    const groups: DayGroup[] = [];
    for (const entry of this.entries()) {
      const last = groups.at(-1);
      if (last?.date === entry.date) last.entries.push(entry);
      else groups.push({ date: entry.date, entries: [entry] });
    }
    return groups;
  });

  private lastTicked: number | null = null;

  protected tick(entry: Entry, event: MouseEvent): void {
    const ids = this.entries().map((candidate) => candidate.id);
    const selection = new Set(this.selection());
    const ticking = !selection.has(entry.id);

    const from = this.lastTicked === null ? -1 : ids.indexOf(this.lastTicked);
    const to = ids.indexOf(entry.id);
    const range =
      event.shiftKey && from >= 0
        ? ids.slice(Math.min(from, to), Math.max(from, to) + 1)
        : [entry.id];
    for (const id of range) {
      if (ticking) selection.add(id);
      else selection.delete(id);
    }

    this.lastTicked = entry.id;
    this.selection.set(selection);
  }

  /** The last segment of "Moradia / Energia": the full path goes in the tooltip. */
  protected leaf(path: string): string {
    return path.slice(path.lastIndexOf(' / ') + (path.includes(' / ') ? 3 : 0));
  }
}
