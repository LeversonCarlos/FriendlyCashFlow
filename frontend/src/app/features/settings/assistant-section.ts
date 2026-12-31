import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatRadioModule } from '@angular/material/radio';
import { MatStepper, MatStepperModule } from '@angular/material/stepper';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { Assistant, AssistantApi, AssistantProvider } from '../../core/api/assistant.api';
import { Session } from '../../core/auth/session';
import { Formatter } from '../../core/format/formatter';
import { Loadable } from '../../core/loadable';
import { Notifier } from '../../core/notifier';
import { Confirm } from '../../shared/confirm';
import { Icon } from '../../shared/icon';
import { LoadState } from '../../shared/load-state';
import { PROVIDER_GUIDES, suggestedModel } from './assistant-providers';

const DAY = 24 * 60 * 60 * 1000;

@Component({
  selector: 'fcf-assistant-section',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    FormsModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatRadioModule,
    MatStepperModule,
    TranslocoDirective,
    Icon,
    LoadState,
  ],
  templateUrl: './assistant-section.html',
  styleUrl: './assistant-section.scss',
})
export class AssistantSection {
  private readonly api = inject(AssistantApi);
  private readonly notifier = inject(Notifier);
  private readonly confirm = inject(Confirm);
  protected readonly session = inject(Session);
  protected readonly fmt = inject(Formatter);

  protected readonly data = new Loadable<Assistant>();
  protected readonly changing = signal(false);

  protected readonly provider = signal<AssistantProvider | null>(null);
  protected readonly endpoint = signal('');
  protected readonly apiKey = signal('');
  protected readonly showKey = signal(false);
  protected readonly models = signal<string[]>([]);
  protected readonly model = signal('');

  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);

  protected readonly guides = computed(() => {
    const offered = this.data.value()?.providers ?? [];
    return PROVIDER_GUIDES.filter((guide) => offered.includes(guide.id));
  });
  protected readonly guide = computed(
    () => PROVIDER_GUIDES.find((guide) => guide.id === this.provider()) ?? null,
  );
  protected readonly keepsKey = computed(() => {
    const current = this.data.value();
    return (
      current?.source === 'workspace' &&
      current.provider === this.provider() &&
      !current.keyUnreadable &&
      this.provider() !== 'custom'
    );
  });
  protected readonly matchingModels = computed(() => {
    const typed = this.model().trim().toLowerCase();
    return this.models().filter((model) => model.toLowerCase().includes(typed));
  });
  protected readonly keyAge = computed(() => {
    const registered = this.data.value()?.keyRegisteredAt;
    return registered ? Math.floor((Date.now() - Date.parse(registered)) / DAY) : null;
  });

  constructor() {
    this.reload();
  }

  protected reload(): void {
    void this.data.load(() => this.api.get());
  }

  protected start(): void {
    const current = this.data.value();
    this.provider.set(current?.source === 'workspace' ? (current.provider ?? null) : null);
    this.endpoint.set('');
    this.apiKey.set('');
    this.models.set([]);
    this.model.set(current?.source === 'workspace' ? (current.model ?? '') : '');
    this.failure.set(null);
    this.changing.set(true);
  }

  protected pick(provider: AssistantProvider): void {
    this.provider.set(provider);
    this.failure.set(null);
  }

  protected async check(stepper: MatStepper): Promise<void> {
    const provider = this.provider();
    if (!provider) return;
    this.busy.set(true);
    this.failure.set(null);
    try {
      const models = await this.api.models(this.choice(provider));
      this.models.set(models);
      if (!models.includes(this.model())) {
        this.model.set(this.guide() ? suggestedModel(this.guide()!, models) : '');
      }
      stepper.next();
    } catch (error) {
      this.fail(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async save(): Promise<void> {
    const provider = this.provider();
    const model = this.model().trim();
    if (!provider) return;
    this.busy.set(true);
    this.failure.set(null);
    try {
      this.data.value.set(await this.api.save({ ...this.choice(provider), model }));
      this.apiKey.set('');
      this.changing.set(false);
      this.notifier.done('assistant.saved');
    } catch (error) {
      this.fail(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(): Promise<void> {
    if (!(await this.confirm.ask('assistant.confirmRemove'))) return;
    try {
      await this.api.remove();
      this.notifier.done('assistant.removed');
      this.reload();
    } catch (error) {
      this.notifier.failed(error);
    }
  }

  protected fieldError(name: string): string | null {
    return this.failure()?.field(name) ?? null;
  }

  private choice(provider: AssistantProvider) {
    return {
      provider,
      endpoint: provider === 'custom' ? this.endpoint().trim() : undefined,
      apiKey: this.apiKey().trim() || undefined,
    };
  }

  private fail(error: unknown): void {
    if (error instanceof ApiError && error.isValidation) this.failure.set(error);
    else this.notifier.failed(error);
  }
}
