import { AssistantProvider } from '../../core/api/assistant.api';

export interface ProviderGuide {
  id: AssistantProvider;
  name: string;
  keysUrl?: string;
  termsUrl?: string;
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

export function suggestedModel(guide: ProviderGuide, models: string[]): string {
  for (const part of guide.prefers) {
    const match = models.find((model) => model.includes(part));
    if (match) return match;
  }
  return models.length === 1 ? models[0] : '';
}
