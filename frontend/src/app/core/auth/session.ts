import { HttpBackend, HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../api/api-error';
import { Me, SessionResponse, WorkspaceRole } from '../api/models';

const ROLE_LEVEL: Record<WorkspaceRole, number> = { none: 0, viewer: 1, editor: 2, owner: 3 };
const AUTH = '/api/v1/auth';

/**
 * The signed-in user. The access token lives only in memory; what survives a reload is the
 * HttpOnly refresh cookie, which the browser sends to `/auth/refresh` and scripts cannot read.
 */
@Injectable({ providedIn: 'root' })
export class Session {
  // Its own client, without interceptors: renewing the session must not wait on itself.
  private readonly http = new HttpClient(inject(HttpBackend));
  private readonly state = signal<SessionResponse | null>(null);
  private renewing: Promise<boolean> | null = null;

  readonly user = computed<Me | null>(() => this.state()?.user ?? null);
  readonly signedIn = computed(() => this.state() !== null);
  readonly workspace = computed(() => this.user()?.workspace ?? null);
  readonly canEdit = computed(() => this.atLeast('editor'));
  readonly isOwner = computed(() => this.atLeast('owner'));

  get accessToken(): string | null {
    return this.state()?.accessToken ?? null;
  }

  atLeast(role: WorkspaceRole): boolean {
    return ROLE_LEVEL[this.workspace()?.role ?? 'none'] >= ROLE_LEVEL[role];
  }

  /** What the sign-in screen needs before anyone is in: whether this installation takes new accounts. */
  options(): Promise<{ allowRegistration: boolean }> {
    return firstValueFrom(this.http.get<{ allowRegistration: boolean }>(`${AUTH}/options`));
  }

  async signIn(email: string, password: string): Promise<void> {
    this.open(await this.post(`${AUTH}/login`, { email, password }));
  }

  async register(name: string, email: string, password: string): Promise<void> {
    this.open(await this.post(`${AUTH}/register`, { name, email, password }));
  }

  /** Takes a session answered by the API, e.g. after switching workspace. */
  open(session: SessionResponse): void {
    this.state.set(session);
  }

  refreshUser(user: Me): void {
    this.state.update((current) => (current ? { ...current, user } : current));
  }

  /** Renews the session with the refresh cookie. Concurrent callers share one request. */
  renew(): Promise<boolean> {
    this.renewing ??= this.post(`${AUTH}/refresh`)
      .then((session) => {
        this.open(session);
        return true;
      })
      .catch(() => {
        this.state.set(null);
        return false;
      })
      .finally(() => (this.renewing = null));
    return this.renewing;
  }

  async signOut(): Promise<void> {
    const token = this.accessToken;
    this.state.set(null);
    await firstValueFrom(
      this.http.post(`${AUTH}/logout`, null, {
        withCredentials: true,
        headers: token ? { Authorization: `Bearer ${token}` } : {},
      }),
    ).catch(() => undefined);
  }

  private post(url: string, body: unknown = null): Promise<SessionResponse> {
    return firstValueFrom(
      this.http.post<SessionResponse>(url, body, { withCredentials: true }),
    ).catch((failure: unknown) => {
      throw failure instanceof HttpErrorResponse ? ApiError.from(failure) : failure;
    });
  }
}
