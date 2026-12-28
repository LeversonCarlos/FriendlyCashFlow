import { AssistantProvider } from '../../core/api/assistant.api';

/**
 * What a person needs to know to pick a provider and get a key from it. The addresses of the
 * services themselves live on the server; these are the pages a person opens in the browser.
 * What each one charges and does with what it receives changes over time, so the words about
 * it (in the translations, under `assistant.providers`) are short and every provider links to
 * its own page, which is the one to trust.
 */
export interface ProviderGuide {
  id: AssistantProvider;
  name: string;
  /** Where a key is created. */
  keysUrl?: string;
  /** Where the provider says what it charges, limits and does with the data. */
  termsUrl?: string;
  /** Parts of the names of the models that are enough for reading a statement, cheapest first. */
  prefers: string[];
}

export const PROVIDER_GUIDES: ProviderGuide[] = [
  {
    id: 'gemini',
    name: 'Google Gemini',
    keysUrl: 'https://aistudio.google.com/apikey',
    termsUrl: 'https://ai.google.dev/gemini-api/docs/rate-limits',
    prefers: ['flash-lite', 'flash'],
  },
  {
    id: 'deepseek',
    name: 'DeepSeek',
    keysUrl: 'https://platform.deepseek.com/api_keys',
    termsUrl: 'https://api-docs.deepseek.com/quick_start/pricing',
    prefers: ['chat'],
  },
  {
    id: 'openai',
    name: 'OpenAI',
    keysUrl: 'https://platform.openai.com/api-keys',
    termsUrl: 'https://openai.com/api/pricing/',
    prefers: ['mini', 'nano'],
  },
  {
    id: 'anthropic',
    name: 'Anthropic Claude',
    keysUrl: 'https://platform.claude.com/settings/keys',
    termsUrl: 'https://platform.claude.com/docs/en/api/openai-sdk',
    prefers: ['haiku', 'sonnet'],
  },
  { id: 'custom', name: '', prefers: [] },
];

/** The model to suggest among those a key opens: the first that matches what the guide prefers. */
export function suggestedModel(guide: ProviderGuide, models: string[]): string {
  for (const part of guide.prefers) {
    const match = models.find((model) => model.includes(part));
    if (match) return match;
  }
  return models.length === 1 ? models[0] : '';
}
