import { defineConfig } from '@playwright/test';
import { existsSync } from 'node:fs';

// Choices of this machine (the browser to use, the account to take pictures of) stay out of git.
if (existsSync('.env.local')) process.loadEnvFile('.env.local');

/**
 * Three projects against an application already running (FCF_BASE_URL, default the dev server):
 *
 *   journey   what a new user does, with made-up data. Runs anywhere.
 *   evidence  walks an existing account and saves a picture of every screen for the user guide.
 *             It needs FCF_EVIDENCE_EMAIL and FCF_EVIDENCE_PASSWORD and writes to ./evidence,
 *             which is never committed: the pictures show whatever data that account holds.
 *
 *   showcase  records a made-up household through the API and takes the pictures of the README
 *             and of the design system (.docs/images), in English. Those are committed: nothing in
 *             them is real.
 *
 * FCF_BROWSER_CHANNEL picks an installed browser (msedge, chrome) instead of the bundled Chromium.
 * Any of these variables may also be written in a `.env.local` file beside this one.
 */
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
      // One long test: a step that cannot find its target fails on its own, not after the whole budget.
      use: { viewport: { width: 1440, height: 900 }, actionTimeout: 20_000 },
    },
    {
      name: 'showcase',
      testMatch: 'showcase/*.spec.ts',
    },
  ],
});
