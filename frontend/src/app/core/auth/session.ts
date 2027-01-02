import { HttpBackend, HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../api/api-error';
import { Me, SessionResponse, WorkspaceRole } from '../api/models';

const ROLE_LEVEL: Record<WorkspaceRole, number> = { none: 0, viewer: 1, editor: 2, owner: 3 };
const AUTH = '/api/v1/auth';

/** The access token stays in memory. The refresh token is an HttpOnly cookie. */
@Injectable({ providedIn: 'root' })
export class Session {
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

  options(): Promise<{ allowRegistration: boolean }> {
    return firstValueFrom(this.http.get<{ allowRegistration: boolean }>(`${AUTH}/options`));
  }

  async signIn(email: string, password: string): Promise<void> {
    this.open(await this.post(`${AUTH}/login`, { email, password }));
  }

  async register(
    name: string,
    email: string,
    password: string,
    invite: string | null = null,
  ): Promise<void> {
    this.open(await this.post(`${AUTH}/register`, { name, email, password, invite }));
  }

  open(session: SessionResponse): void {
    this.state.set(session);
  }

  refreshUser(user: Me): void {
    this.state.update((current) => (current ? { ...current, user } : current));
  }

  /** Concurrent callers share one request. */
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
