import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoDirective } from '@jsverse/transloco';
import { AuditRecord, Paged } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Formatter } from '../../core/format/formatter';
import { Loadable } from '../../core/loadable';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';

const PAGE_SIZE = 50;

/** Who changed what, and whether it was a person or an access token. Owners only. */
@Component({
  selector: 'fcf-audit-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, TranslocoDirective, Icon, LoadState],
  styles: `
    fcf-icon {
      vertical-align: -3px;
    }
    .pager {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 8px;
      padding: 10px 14px;
      border-top: 1px solid var(--fcf-line);
    }
    td.when {
      white-space: nowrap;
    }
    table.data td:first-child,
    table.data th:first-child {
      padding-left: 18px;
    }
  `,
  template: `
    <section class="panel" *transloco="let t">
      <div class="panel-head">
        <h2>{{ t('audit.title') }}</h2>
        <span class="hint">{{ t('audit.hint') }}</span>
      </div>
      <fcf-load-state [of]="records" (retry)="load()" />
      @if (records.value(); as page) {
        @if (page.items.length > 0) {
          <div class="table-scroll">
            <table class="data">
              <thead>
                <tr>
                  <th>{{ t('audit.when') }}</th>
                  <th>{{ t('audit.who') }}</th>
                  <th>{{ t('audit.action') }}</th>
                  <th>{{ t('audit.detail') }}</th>
                </tr>
              </thead>
              <tbody>
                @for (record of page.items; track record.id) {
                  <tr>
                    <td class="when num">{{ fmt.timestamp(record.at) }}</td>
                    <td>
                      <fcf-icon [name]="record.actor === 'apiToken' ? 'key' : 'user'" [size]="16" />
                      {{ record.actorName }}
                      @if (record.actor === 'apiToken') {
                        <span class="tag">{{ t('audit.viaToken') }}</span>
                      }
                    </td>
                    <td>
                      <code>{{ record.action }}</code>
                    </td>
                    <td class="muted">{{ record.summary }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <div class="pager">
            <span class="muted small">{{
              t('audit.range', { from: first(), to: last(), total: page.total })
            }}</span>
            <button
              matIconButton
              type="button"
              [disabled]="pageNumber() === 1"
              [attr.aria-label]="t('audit.newer')"
              (click)="go(-1)"
            >
              <fcf-icon name="chevron-left" />
            </button>
            <button
              matIconButton
              type="button"
              [disabled]="last() >= page.total"
              [attr.aria-label]="t('audit.older')"
              (click)="go(1)"
            >
              <fcf-icon name="chevron-right" />
            </button>
          </div>
        } @else {
          <p class="panel-body muted">{{ t('audit.empty') }}</p>
        }
      }
    </section>
  `,
})
export class AuditSection {
  private readonly api = inject(WorkspaceApi);
  protected readonly fmt = inject(Formatter);

  protected readonly records = new Loadable<Paged<AuditRecord>>();
  protected readonly pageNumber = signal(1);
  protected readonly first = computed(() => (this.pageNumber() - 1) * PAGE_SIZE + 1);
  protected readonly last = computed(
    () => this.first() + (this.records.value()?.items.length ?? 0) - 1,
  );

  constructor() {
    this.load();
  }

  protected load(): void {
    const page = this.pageNumber();
    void this.records.load(() => this.api.audit(page, PAGE_SIZE));
  }

  protected go(step: number): void {
    this.pageNumber.update((page) => page + step);
    this.load();
  }
}
