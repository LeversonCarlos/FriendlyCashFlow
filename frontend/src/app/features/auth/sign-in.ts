import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoDirective } from '@jsverse/transloco';
import { ApiError } from '../../core/api/api-error';
import { Invitation } from '../../core/api/models';
import { WorkspaceApi } from '../../core/api/workspace.api';
import { Session } from '../../core/auth/session';
import { Icon } from '../../shared/icon';
import { WayIn } from './way-in';

const MIN_PASSWORD = 8;

@Component({
  selector: 'fcf-sign-in',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoDirective,
    Icon,
    WayIn,
  ],
  templateUrl: './sign-in.html',
  styleUrl: './sign-in.scss',
})
export class SignIn {
  private readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly workspaces = inject(WorkspaceApi);

  readonly mode = input<'sign-in' | 'sign-up'>('sign-in');
  protected readonly registering = computed(() => this.mode() === 'sign-up');

  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: [''],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });
  protected readonly busy = signal(false);
  protected readonly failure = signal<ApiError | null>(null);
  protected readonly showPassword = signal(false);
  protected readonly minPassword = MIN_PASSWORD;
  protected readonly open = signal<boolean | null>(null);

  protected readonly invite = this.route.snapshot.fragment;
  protected readonly invitation = signal<Invitation | null>(null);

  constructor() {
    if (this.invite) {
      this.form.controls.email.disable();
      void this.readInvite(this.invite);
    }

    void this.session
      .options()
      .then((options) => this.open.set(options.allowRegistration))
      // The server still refuses when registration is closed.
      .catch(() => this.open.set(true));

    effect(() => {
      if (!this.invite && this.registering() && this.open() === false)
        void this.router.navigateByUrl('/sign-in');
    });
  }

  protected async submit(): Promise<void> {
    const { name, email, password } = this.form.getRawValue();
    const incomplete =
      this.form.invalid || (this.registering() && (!name.trim() || password.length < MIN_PASSWORD));
    if (incomplete) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);
    this.failure.set(null);
    try {
      if (this.registering())
        await this.session.register(name.trim(), email, password, this.invite);
      else await this.session.signIn(email, password);

      if (this.invite) await this.join(this.invite);
      else
        await this.router.navigateByUrl(this.route.snapshot.queryParamMap.get('returnTo') ?? '/');
    } catch (error) {
      this.failure.set(error instanceof ApiError ? error : new ApiError(0, ''));
    } finally {
      this.busy.set(false);
    }
  }

  private async readInvite(token: string): Promise<void> {
    try {
      const invitation = await this.workspaces.invitation(token);
      if (invitation.hasAccount === this.registering()) return await this.showInvite(token);
      this.form.controls.email.setValue(invitation.email);
      this.invitation.set(invitation);
    } catch {
      await this.showInvite(token);
    }
  }

  private async join(token: string): Promise<void> {
    try {
      if (!this.registering()) this.session.open(await this.workspaces.accept(token));
      await this.router.navigate(['/'], { replaceUrl: true });
    } catch {
      await this.showInvite(token);
    }
  }

  private async showInvite(token: string): Promise<void> {
    await this.router.navigate(['/invite'], { fragment: token, replaceUrl: true });
  }
}
