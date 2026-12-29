import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective } from '@jsverse/transloco';
import { Icon } from './icon';

/**
 * A list in a card of its own: what it is and how many it holds at the head, a field to find
 * a line in it, and a button to close it. The list scrolls inside the card, so that a long one
 * does not push the cards after it out of the screen.
 */
@Component({
  selector: 'fcf-list-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, TranslocoDirective, Icon],
  styles: `
    @use 'styles/viewport';

    :host {
      display: block;
      min-width: 0;
      container-type: inline-size;
    }
    .panel-head {
      align-items: center;
      gap: 4px 12px;
      min-height: 52px;
      padding-block: 8px;
    }
    // What the card is called is never cut: the field beside it is what gives way.
    h2 {
      flex: 1 0 auto;
      white-space: nowrap;

      span {
        margin-left: 6px;
      }
    }
    .find {
      display: flex;
      flex: 0 1 240px;
      align-items: center;
      gap: 8px;
      min-width: 0;
      height: 34px;
      padding: 0 10px;
      border: 1px solid var(--fcf-line);
      border-radius: var(--fcf-radius-control);
      color: var(--fcf-ink-faint);

      &:focus-within {
        border-color: var(--fcf-accent);
      }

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
    // A narrow card has no room for the three in a line: the field takes the next one.
    @container (max-width: 480px) {
      .panel-head {
        flex-wrap: wrap;
      }
      .find {
        flex-basis: 100%;
        order: 1;
        margin-bottom: 4px;
      }
    }
    .lines {
      max-height: max(280px, calc(100dvh - 330px));
      overflow-y: auto;
      border-top: 1px solid var(--fcf-line);

      @include viewport.phone {
        max-height: 60dvh;
      }
    }
    .none {
      margin: 0;
      padding: 14px 18px;

      @include viewport.phone {
        padding-inline: var(--fcf-gutter);
      }
    }
  `,
  template: `
    <section class="panel" *transloco="let t">
      <div class="panel-head">
        <h2>
          {{ title() }}
          <span class="muted small num">{{ count() }}</span>
        </h2>
        @if (open() && searchable()) {
          <label class="find">
            <fcf-icon name="search" [size]="16" />
            <input
              #find
              type="search"
              autocomplete="off"
              [placeholder]="t('common.find')"
              [attr.aria-label]="t('common.find') + ': ' + title()"
              [value]="search()"
              (input)="search.set(find.value)"
            />
          </label>
        }
        <button matButton type="button" [attr.aria-expanded]="open()" (click)="open.set(!open())">
          {{ t(open() ? 'common.hide' : 'common.show') }}
        </button>
      </div>
      @if (open()) {
        <div class="lines">
          @if (count() === 0) {
            <p class="none muted">{{ t('pickers.nothingFound') }}</p>
          }
          <ng-content />
        </div>
      }
    </section>
  `,
})
export class ListCard {
  readonly title = input.required<string>();
  /** How many lines it holds, already counting what was typed in the field. */
  readonly count = input.required<number>();
  /** A list short enough to be seen whole needs no field to find a line in it. */
  readonly searchable = input(true);
  readonly open = model(true);
  readonly search = model('');
}
