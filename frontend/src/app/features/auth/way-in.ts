import { ChangeDetectionStrategy, Component } from '@angular/core';
import { TranslocoDirective } from '@jsverse/transloco';
import { PROJECT } from '../../core/project';
import { Icon } from '../../shared/icon';
import { Logo } from '../../shared/logo';

@Component({
  selector: 'fcf-way-in',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoDirective, Icon, Logo],
  styleUrl: './way-in.scss',
  template: `
    <main class="way-in" *transloco="let t">
      <section class="sheet">
        <div class="book">
          <fcf-logo [size]="36" />
          <span>Friendly Cash Flow</span>
        </div>
        <ng-content />
      </section>

      <footer class="imprint">
        <span>{{ t('auth.openSource') }}</span>
        <a [href]="project.repository" target="_blank" rel="noopener">
          <fcf-icon name="code" [size]="16" /> {{ t('auth.sourceCode') }}
        </a>
      </footer>
    </main>
  `,
})
export class WayIn {
  protected readonly project = PROJECT;
}
