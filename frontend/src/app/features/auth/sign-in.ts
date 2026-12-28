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
import { Session } from '../../core/auth/session';
import { PROJECT } from '../../core/project';
import { Icon } from '../../shared/icon';
import { Logo } from '../../shared/logo';

const MIN_PASSWORD = 8;

/** Signing in and signing up share one screen: the same fields, plus the name for who is new. */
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
    Logo,
  ],
  templateUrl: './sign-in.html',
  styleUrl: './sign-in.scss',
})
export class SignIn {
  private readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /** Comes from the route: `sign-in` or `sign-up`. */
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
  protected readonly project = PROJECT;
  /**
   * Whether this installation takes new accounts. Unknown until the server says: the offer to
   * create one only shows once it is known to be open, so it never appears and then vanishes.
   */
  protected readonly open = signal<boolean | null>(null);

  constructor() {
    void this.session
      .options()
      .then((options) => this.open.set(options.allowRegistration))
      // A server that cannot say is treated as open: it is the one that refuses in the end.
      .catch(() => this.open.set(true));

    // The address of signing up leads nowhere on an installation that is closed.
    effect(() => {
      if (this.registering() && this.open() === false) void this.router.navigateByUrl('/sign-in');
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
      if (this.registering()) await this.session.register(name.trim(), email, password);
      else await this.session.signIn(email, password);
      await this.router.navigateByUrl(this.route.snapshot.queryParamMap.get('returnTo') ?? '/');
    } catch (error) {
      this.failure.set(error instanceof ApiError ? error : new ApiError(0, ''));
    } finally {
      this.busy.set(false);
    }
  }
}
