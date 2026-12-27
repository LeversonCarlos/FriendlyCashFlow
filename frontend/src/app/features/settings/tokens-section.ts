import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiToken, ApiTokenCreated } from '../../core/api/models';
import { ApiTokensApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';

const EXPIRIES: (number | null)[] = [30, 90, 365, null];

/**
 * Access tokens for programs and AI agents. A token reaches this workspace only, reads or also
 * writes according to its scope, and never manages people, passwords or other tokens.
 */
@Component({
  selector: 'fcf-tokens-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoDirective,
    Icon,
    LoadState,
  ],
  styleUrl: './tokens-section.scss',
  templateUrl: './tokens-section.html',
})
export class TokensSection {
  private readonly api = inject(ApiTokensApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  private readonly document = inject(DOCUMENT);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);
  protected readonly expiries = EXPIRIES;

  protected readonly tokens = new Loadable<ApiToken[]>();
  protected readonly name = signal('');
  protected readonly canWrite = signal(false);
  protected readonly expiresInDays = signal<number | null>(90);
  protected readonly busy = signal(false);
  /** The token just created. Its secret is shown this once and cannot be fetched again. */
  protected readonly created = signal<ApiTokenCreated | null>(null);

  protected readonly origin = this.document.location.origin;
  protected readonly example = computed(
    () =>
      `curl -H "Authorization: Bearer ${this.created()?.secret ?? 'fcf_…'}" \\\n     "${this.origin}/api/v1/dashboard"`,
  );

  constructor() {
    this.load();
  }

  protected load(): void {
    void this.tokens.load(() => this.api.list());
  }

  protected async create(): Promise<void> {
    this.busy.set(true);
    try {
      this.created.set(
        await this.api.create(this.name().trim(), this.canWrite(), this.expiresInDays()),
      );
      this.name.set('');
      this.load();
    } catch (error) {
      this.notifier.failed(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async copy(text: string): Promise<void> {
    await this.document.defaultView?.navigator.clipboard.writeText(text);
    this.notifier.done('tokens.copied');
  }

  protected async revoke(token: ApiToken): Promise<void> {
    if (!(await this.confirm.ask('tokens.confirmRevoke', { name: token.name }))) return;
    try {
      await this.api.revoke(token.id);
      if (this.created()?.token.id === token.id) this.created.set(null);
      this.load();
      this.notifier.done('tokens.revoked');
    } catch (error) {
      this.notifier.failed(error);
    }
  }
}
