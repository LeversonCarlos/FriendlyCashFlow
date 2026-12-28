import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API } from './ledger.api';
import { IsoDate } from './models';

/** The providers the server knows the address of; `custom` is any address, when the installation allows it. */
export type AssistantProvider = 'deepseek' | 'gemini' | 'openai' | 'anthropic' | 'custom';

/** The language model in force for the workspace. The key itself never comes back from the server. */
export interface Assistant {
  available: boolean;
  /** Set on the settings screen (`workspace`) or by whoever runs the server (`installation`). */
  source?: 'workspace' | 'installation' | null;
  provider?: AssistantProvider | null;
  /** Where what is sent goes. */
  host?: string | null;
  model?: string | null;
  /** The last characters of the registered key. */
  keyHint?: string | null;
  keyRegisteredAt?: IsoDate | null;
  /** A key is stored but can no longer be read: it has to be registered again. */
  keyUnreadable: boolean;
  providers: AssistantProvider[];
}

export interface AssistantChoice {
  provider: AssistantProvider;
  /** Only for `custom`. */
  endpoint?: string;
  /** Left out, the key already registered for the same provider is used. */
  apiKey?: string;
}

/** The language model that reads what the rules of the application do not, and how it is set. */
@Injectable({ providedIn: 'root' })
export class AssistantApi {
  private readonly http = inject(HttpClient);

  get(): Promise<Assistant> {
    return firstValueFrom(this.http.get<Assistant>(`${API}/assistant`));
  }

  /** Asks the provider which models a key opens: it is how a key is checked before saving. */
  models(choice: AssistantChoice): Promise<string[]> {
    return firstValueFrom(this.http.post<string[]>(`${API}/assistant/models`, choice));
  }

  /** The server calls the model once before saving, so what is saved is known to work. */
  save(choice: AssistantChoice & { model: string }): Promise<Assistant> {
    return firstValueFrom(this.http.put<Assistant>(`${API}/assistant`, choice));
  }

  remove(): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/assistant`));
  }
}
