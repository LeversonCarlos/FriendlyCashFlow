import { defineConfig } from '@playwright/test';
import { existsSync } from 'node:fs';

if (existsSync('.env.local')) process.loadEnvFile('.env.local');

export default defineConfig({
  testDir: '.',
  outputDir: 'test-results',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : [['list']],
  timeout: 90_000,
  expect: { timeout: 15_000 },
  use: {
    baseURL: process.env.FCF_BASE_URL ?? 'http://localhost:4200',
    channel: process.env.FCF_BROWSER_CHANNEL || undefined,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'journey',
      testMatch: 'tests/**/*.spec.ts',
      use: { viewport: { width: 1280, height: 800 } },
    },
    {
      name: 'evidence',
      testMatch: 'guide/capture.spec.ts',
      use: { viewport: { width: 1440, height: 900 }, actionTimeout: 20_000 },
    },
    {
      name: 'showcase',
      testMatch: 'showcase/*.spec.ts',
    },
  ],
});
