import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoDirective } from '@jsverse/transloco';
import { EntryType } from '../core/api/models';
import { Icon } from './icon';

/** How an entry stands, settled or still open: the mark that comes before what the entry is. */
@Component({
  selector: 'fcf-entry-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatTooltipModule, TranslocoDirective, Icon],
  styles: `
    :host {
      display: flex;
      color: var(--fcf-ink-faint);
    }
    .settled {
      color: var(--fcf-ink-soft);
    }
  `,
  template: `
    <fcf-icon
      *transloco="let t"
      [name]="paid() ? 'paid' : 'pending'"
      [size]="16"
      [class.settled]="paid()"
      [matTooltip]="t(label())"
      [attr.aria-label]="t(label())"
    />
  `,
})
export class EntryStateMark {
  readonly type = input.required<EntryType>();
  readonly paid = input.required<boolean>();

  protected readonly label = computed(() => {
    if (!this.paid()) return 'entries.stateOpen';
    return this.type() === 'income' ? 'entries.stateReceived' : 'entries.statePaid';
  });
}
