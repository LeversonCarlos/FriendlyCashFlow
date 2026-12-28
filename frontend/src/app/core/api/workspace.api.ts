import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, query } from './ledger.api';
import {
  ApiToken,
  ApiTokenCreated,
  ImportResult,
  Me,
  Member,
  SessionResponse,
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

  /** Creates a workspace and moves the session into it. */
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

  /** Renames the workspace in use and, when a currency is given, changes the one it is kept in. */
  change(name: string, currency?: string): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/workspace`, { name, currency }));
  }

  me(): Promise<Me> {
    return firstValueFrom(this.http.get<Me>(`${API}/me`));
  }

  members(): Promise<Member[]> {
    return firstValueFrom(this.http.get<Member[]>(`${API}/workspace/members`));
  }

  addMember(email: string, role: WorkspaceRole): Promise<Member> {
    return firstValueFrom(this.http.post<Member>(`${API}/workspace/members`, { email, role }));
  }

  changeRole(userId: string, role: WorkspaceRole): Promise<void> {
    return firstValueFrom(this.http.put<void>(`${API}/workspace/members/${userId}`, { role }));
  }

  removeMember(userId: string): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/workspace/members/${userId}`));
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

  /**
   * Sends a CSV file as it is on disk. With `dryRun` nothing is saved: the answer tells what
   * would be created.
   */
  entries(file: Blob, dryRun: boolean): Promise<ImportResult> {
    return firstValueFrom(
      this.http.post<ImportResult>(`${API}/import/entries`, file, {
        params: query({ dryRun }),
        headers: { 'Content-Type': 'text/csv' },
      }),
    );
  }
}
