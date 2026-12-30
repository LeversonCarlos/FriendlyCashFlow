import { CdkConnectedOverlay, CdkOverlayOrigin, ConnectedPosition } from '@angular/cdk/overlay';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  model,
  signal,
  viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective } from '@jsverse/transloco';
import { Autofocus } from '../autofocus';
import { Icon, IconName } from '../icon';
import { PickerOption, matching } from './option';

/** Below the control and aligned to its right edge, which is where the bars keep their filters. */
export const BELOW: ConnectedPosition[] = [
  { originX: 'end', originY: 'bottom', overlayX: 'end', overlayY: 'top', offsetY: 6 },
  { originX: 'start', originY: 'bottom', overlayX: 'start', overlayY: 'top', offsetY: 6 },
  { originX: 'end', originY: 'top', overlayX: 'end', overlayY: 'bottom', offsetY: -6 },
];

/** Below the heading of a column and aligned to where the column starts. */
const UNDER_COLUMN: ConnectedPosition[] = [
  { originX: 'start', originY: 'bottom', overlayX: 'start', overlayY: 'top', offsetY: 4 },
  { originX: 'end', originY: 'bottom', overlayX: 'end', overlayY: 'top', offsetY: 4 },
];

/**
 * A filter that takes several options at once. On the bar of a screen it says, closed, what is
 * chosen in a few words. As the heading of a column of a list it is the name of the column with
 * a funnel, the way a spreadsheet filters: given how many lines each option has, it lists only
 * the options that would bring something, with that number beside each.
 */
@Component({
  selector: 'fcf-option-filter',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    CdkConnectedOverlay,
    CdkOverlayOrigin,
    MatButtonModule,
    TranslocoDirective,
    Autofocus,
    Icon,
  ],
  styles: `
    .summary {
      max-width: 22ch;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .column {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      max-width: 100%;
      height: 24px;
      margin-left: -6px;
      padding: 0 6px;
      border: 0;
      border-radius: 6px;
      background: none;
      color: inherit;
      font: inherit;
      cursor: pointer;

      fcf-icon {
        color: var(--fcf-ink-faint);
      }

      &:hover,
      &[aria-expanded='true'] {
        background: var(--fcf-surface-sunken);
        color: var(--fcf-ink);
      }

      &.chosen {
        background: var(--fcf-brand-soft);
        color: var(--fcf-brand-strong);
        font-weight: 600;

        fcf-icon {
          color: inherit;
        }
      }
    }
    .several {
      font-variant-numeric: tabular-nums;
    }
    .find {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 10px 12px;
      border-bottom: 1px solid var(--fcf-line);
      color: var(--fcf-ink-faint);

      input {
        flex: 1;
        min-width: 0;
        border: 0;
        outline: 0;
        background: none;
        color: var(--fcf-ink);
        font: inherit;
      }
    }
    .options {
      flex: 1;
      min-height: 0;
      padding: 4px 0;
      overflow-y: auto;
    }
    .group {
      padding: 8px 12px 2px;
      color: var(--fcf-ink-faint);
      font-size: 0.8rem;
    }
    .option {
      display: flex;
      align-items: center;
      gap: 10px;
      padding: 6px 12px;
      cursor: pointer;

      &:hover,
      &:focus-within {
        background: var(--fcf-surface-sunken);
      }

      input {
        width: 16px;
        height: 16px;
        margin: 0;
        accent-color: var(--fcf-brand);
      }

      fcf-icon {
        color: var(--fcf-ink-soft);
      }

      .text {
        flex: 1;
        min-width: 0;
        overflow: hidden;
        text-overflow: ellipsis;
        white-space: nowrap;
      }

      .hint {
        color: var(--fcf-ink-faint);
        font-size: 0.86rem;
        font-variant-numeric: tabular-nums;
      }
    }
    .nothing {
      padding: 14px 12px;
      color: var(--fcf-ink-soft);
    }
    .foot {
      display: flex;
      justify-content: space-between;
      padding: 6px 8px;
      border-top: 1px solid var(--fcf-line);
    }
  `,
  template: `
    <ng-container *transloco="let t">
      @if (column(); as heading) {
        <button
          #origin="cdkOverlayOrigin"
          cdkOverlayOrigin
          type="button"
          class="column"
          [class.chosen]="value().length > 0"
          aria-haspopup="dialog"
          [attr.aria-expanded]="open()"
          [attr.aria-label]="label() + ': ' + summary()"
          (click)="open.set(!open())"
        >
          @if (!nameless()) {
            <span>{{ heading }}</span>
          }
          <fcf-icon name="filter" [size]="13" />
          @if (value().length > 0 && !few()) {
            <span class="several">{{ value().length }}</span>
          }
        </button>
      } @else {
        <button
          #origin="cdkOverlayOrigin"
          cdkOverlayOrigin
          type="button"
          class="bar-control"
          [class.chosen]="value().length > 0"
          aria-haspopup="dialog"
          [attr.aria-expanded]="open()"
          [attr.aria-label]="label()"
          (click)="open.set(!open())"
        >
          <fcf-icon [name]="chosenIcon() ?? icon()" [size]="16" />
          <span class="summary">{{ summary() }}</span>
          <fcf-icon class="chevron" name="chevron-down" [size]="14" />
        </button>
      }

      <ng-template
        cdkConnectedOverlay
        cdkConnectedOverlayHasBackdrop
        cdkConnectedOverlayBackdropClass="cdk-overlay-transparent-backdrop"
        [cdkConnectedOverlayOrigin]="origin()!"
        [cdkConnectedOverlayOpen]="open()"
        [cdkConnectedOverlayPositions]="column() ? underColumn : positions"
        (backdropClick)="close()"
        (detach)="close()"
        (overlayKeydown)="$event.key === 'Escape' && close()"
      >
        <div class="popover" role="dialog" [attr.aria-label]="label()">
          @if (!few()) {
            <label class="find">
              <fcf-icon name="search" [size]="16" />
              <input
                #find
                fcfAutofocus
                type="text"
                autocomplete="off"
                [placeholder]="t('pickers.typeToFind')"
                [attr.aria-label]="t('pickers.typeToFind')"
                (input)="typed.set(find.value)"
                (keydown.enter)="tickOnly()"
              />
            </label>
          }
          <div class="options">
            @for (group of groups(); track group.label) {
              @if (group.label) {
                <div class="group">{{ group.label }}</div>
              }
              @for (option of group.options; track option.id) {
                <label class="option">
                  <input
                    type="checkbox"
                    [checked]="value().includes(option.id)"
                    (change)="toggle(option.id)"
                  />
                  @if (option.icon; as optionIcon) {
                    <fcf-icon [name]="optionIcon" [size]="18" />
                  }
                  <span class="text">{{ option.text }}</span>
                  @if (option.hint) {
                    <span class="hint">{{ option.hint }}</span>
                  }
                </label>
              }
            } @empty {
              <div class="nothing">{{ t('pickers.nothingFound') }}</div>
            }
          </div>
          <div class="foot">
            <button matButton type="button" [disabled]="value().length === 0" (click)="clear()">
              {{ allLabel() }}
            </button>
            <button matButton type="button" (click)="close()">{{ t('common.done') }}</button>
          </div>
        </div>
      </ng-template>
    </ng-container>
  `,
})
export class OptionFilter {
  readonly options = input.required<PickerOption[]>();
  readonly value = model<number[]>([]);
  /** What the filter is, for assistive technology: "Contas". */
  readonly label = input.required<string>();
  /** What it says when nothing is chosen: "Todas as contas". */
  readonly allLabel = input.required<string>();
  /** What it says when several are chosen: "3 contas". */
  readonly manyLabel = input.required<(count: number) => string>();
  readonly icon = input.required<IconName>();
  /** When given, the filter is the heading of a column, with this as its name. */
  readonly column = input<string | null>(null);
  /** Only the funnel, for a column whose name is already there doing something else (sorting). */
  readonly nameless = input(false);
  /** A handful of options that never grows: all of them are in sight, so nothing is typed to find one. */
  readonly few = input(false);
  /**
   * How many lines each option has in what is being filtered. When given, the options with none
   * leave the list (unless ticked, so that they can be unticked) and the others show their number.
   */
  readonly counts = input<ReadonlyMap<number, number> | null>(null);

  protected readonly origin = viewChild(CdkOverlayOrigin);
  protected readonly positions = BELOW;
  protected readonly underColumn = UNDER_COLUMN;
  protected readonly open = signal(false);
  protected readonly typed = signal('');
  private readonly offered = computed(() => {
    const counts = this.counts();
    if (!counts) return this.options();
    return this.options()
      .filter((option) => (counts.get(option.id) ?? 0) > 0 || this.value().includes(option.id))
      .map((option) => ({ ...option, hint: String(counts.get(option.id) ?? 0) }));
  });
  protected readonly groups = computed(() => matching(this.offered(), this.typed()));

  private readonly chosen = computed(() =>
    this.options().filter((option) => this.value().includes(option.id)),
  );
  protected readonly summary = computed(() => {
    const chosen = this.chosen();
    if (chosen.length === 0) return this.allLabel();
    return chosen.length === 1 ? chosen[0].text : this.manyLabel()(chosen.length);
  });
  /** With a single option chosen the control wears its icon. */
  protected readonly chosenIcon = computed(() =>
    this.chosen().length === 1 ? this.chosen()[0].icon : undefined,
  );

  protected toggle(id: number): void {
    this.value.update((ids) =>
      ids.includes(id) ? ids.filter((other) => other !== id) : [...ids, id],
    );
  }

  /** Enter after typing takes the single match and closes: the quick way to filter by one. */
  protected tickOnly(): void {
    const matches = this.groups().flatMap((group) => group.options);
    if (matches.length !== 1) return;
    this.value.set([matches[0].id]);
    this.close();
  }

  protected clear(): void {
    this.value.set([]);
  }

  protected close(): void {
    this.open.set(false);
    this.typed.set('');
  }
}
