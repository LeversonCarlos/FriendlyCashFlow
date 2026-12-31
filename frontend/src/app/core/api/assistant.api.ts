import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API } from './ledger.api';
import { IsoDate } from './models';

export type AssistantProvider = 'deepseek' | 'gemini' | 'openai' | 'anthropic' | 'custom';

export interface Assistant {
  available: boolean;
  source?: 'workspace' | 'installation' | null;
  provider?: AssistantProvider | null;
  host?: string | null;
  model?: string | null;
  keyHint?: string | null;
  keyRegisteredAt?: IsoDate | null;
  keyUnreadable: boolean;
  providers: AssistantProvider[];
}

export interface AssistantChoice {
  provider: AssistantProvider;
  endpoint?: string;
  apiKey?: string;
}

@Injectable({ providedIn: 'root' })
export class AssistantApi {
  private readonly http = inject(HttpClient);

  get(): Promise<Assistant> {
    return firstValueFrom(this.http.get<Assistant>(`${API}/assistant`));
  }

  models(choice: AssistantChoice): Promise<string[]> {
    return firstValueFrom(this.http.post<string[]>(`${API}/assistant/models`, choice));
  }

  save(choice: AssistantChoice & { model: string }): Promise<Assistant> {
    return firstValueFrom(this.http.put<Assistant>(`${API}/assistant`, choice));
  }

  remove(): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/assistant`));
  }
}
