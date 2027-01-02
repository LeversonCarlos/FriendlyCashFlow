import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import {
  ApiToken,
  ApiTokenCreated,
  ImportResult,
  Invitation,
  Me,
  Member,
  SessionResponse,
  WorkspaceInvite,
  WorkspaceRole,
} from './models';

@Injectable({ providedIn: 'root' })
export class ProfileApi {
  private readonly http = inject(HttpClient);

  rename(name: string): Promise<Me> {
    return firstValueFrom(this.http.put<Me>(`${API}/me`, { name }));
  }

  changePassword(currentPassword: string, newPassword: string): Promise<void> {
    return firstValueFrom(
      this.http.post<void>(`${API}/me/password`, { currentPassword, newPassword }),
    );
  }
}

@Injectable({ providedIn: 'root' })
export class WorkspaceApi {
  private readonly http = inject(HttpClient);

  create(name: string): Promise<SessionResponse> {
    return firstValueFrom(
      this.http.post<SessionResponse>(`${API}/workspace`, { name }, { withCredentials: true }),
    );
  }

  switchTo(workspaceId: string): Promise<SessionResponse> {
    return firstValueFrom(
      this.http.post<SessionResponse>(`${API}/me/workspace/${workspaceId}`, null, {
        withCredentials: true,
      }),
    );
  }

  change(name: string, currency?: string): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/workspace`, { name, currency }));
  }

  me(): Promise<Me> {
    return firstValueFrom(this.http.get<Me>(`${API}/me`));
  }

  members(): Promise<Member[]> {
    return firstValueFrom(this.http.get<Member[]>(`${API}/workspace/members`));
  }

  changeRole(userId: string, role: WorkspaceRole): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/workspace/members/${userId}`, { role }));
  }

  removeMember(userId: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/workspace/members/${userId}`));
  }

  invites(): Promise<WorkspaceInvite[]> {
    return firstValueFrom(this.http.get<WorkspaceInvite[]>(`${API}/workspace/invites`));
  }

  invite(email: string, role: WorkspaceRole): Promise<WorkspaceInvite> {
    return firstValueFrom(
      this.http.post<WorkspaceInvite>(`${API}/workspace/invites`, { email, role }),
    );
  }

  removeInvite(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/workspace/invites/${id}`));
  }

  invitation(token: string): Promise<Invitation> {
    return firstValueFrom(this.http.post<Invitation>(`${API}/auth/invite`, { token }));
  }

  accept(token: string): Promise<SessionResponse> {
    return firstValueFrom(
      this.http.post<SessionResponse>(`${API}/me/invite`, { token }, { withCredentials: true }),
    );
  }
}

@Injectable({ providedIn: 'root' })
export class ApiTokensApi {
  private readonly http = inject(HttpClient);

  list(): Promise<ApiToken[]> {
    return firstValueFrom(this.http.get<ApiToken[]>(`${API}/tokens`));
  }

  create(name: string, canWrite: boolean, expiresInDays: number | null): Promise<ApiTokenCreated> {
    return firstValueFrom(
      this.http.post<ApiTokenCreated>(`${API}/tokens`, { name, canWrite, expiresInDays }),
    );
  }

  revoke(id: number): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/tokens/${id}`));
  }
}

@Injectable({ providedIn: 'root' })
export class ImportApi {
  private readonly http = inject(HttpClient);

  entries(file: Blob, dryRun: boolean): Promise<ImportResult> {
    return firstValueFrom(
      this.http.post<ImportResult>(`${API}/import/entries`, file, {
        params: query({ dryRun }),
        headers: { 'Content-Type': 'text/csv' },
      }),
    );
  }
}
