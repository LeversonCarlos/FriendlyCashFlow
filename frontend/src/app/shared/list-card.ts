import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective } from '@jsverse/transloco';
import { Icon } from './icon';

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
    .section-head {
      gap: 4px 12px;
    }
    h2 {
      flex: 1 0 auto;
      white-space: nowrap;

      span {
        margin-left: 6px;
        font-weight: 400;
        font-stretch: 94%;
      }
    }
    .find {
      display: flex;
      flex: 0 1 240px;
      align-items: center;
      align-self: center;
      gap: 8px;
      min-width: 0;
      height: 32px;
      margin-block: -6px;
      padding: 0 10px;
      border: 1px solid var(--fcf-line-strong);
      border-radius: var(--fcf-radius-control);
      color: var(--fcf-ink-faint);

      &:focus-within {
        border-color: var(--fcf-brand);
      }

      input {
        flex: 1;
        min-width: 0;
        border: 0;
        outline: 0;
        background: none;
        color: var(--fcf-ink);
      }
    }
    @container (max-width: 480px) {
      .section-head {
        flex-wrap: wrap;
      }
      .find {
        flex-basis: 100%;
        order: 1;
        margin-block: 4px 0;
      }
    }
    .lines {
      max-height: max(280px, calc(100dvh - 330px));
      overflow-y: auto;

      @include viewport.phone {
        max-height: 60dvh;
      }
    }
    .none {
      margin: 0;
      padding: 14px 0;
    }
  `,
  template: `
    <section class="section" *transloco="let t">
      <div class="section-head">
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
  readonly count = input.required<number>();
  readonly searchable = input(true);
  readonly open = model(true);
  readonly search = model('');
}
