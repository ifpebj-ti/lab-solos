import { defineConfig, devices } from '@playwright/test';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEMO_CASES } from './catalog.mjs';

const demoDirectory = path.dirname(fileURLToPath(import.meta.url));
const frontendDirectory = path.resolve(demoDirectory, '../../..');
const outputDirectory = process.env.LAB_DEMO_PLAYWRIGHT_OUTPUT;
const reportFile = process.env.LAB_DEMO_RAW_REPORT;

export default defineConfig({
  testDir: path.join(frontendDirectory, 'e2e'),
  testMatch: DEMO_CASES.map(({ file }) => `**/${file}`),
  outputDir: outputDirectory ?? path.join(demoDirectory, 'artifacts', '.playwright'),
  fullyParallel: false,
  forbidOnly: true,
  retries: 0,
  workers: 1,
  timeout: 240_000,
  expect: { timeout: 10_000 },
  reporter: reportFile
    ? [['json', { outputFile: reportFile }]]
    : [['list']],
  use: {
    ...devices['Desktop Chrome'],
    baseURL: process.env.E2E_BASE_URL ?? 'http://127.0.0.1:4173',
    screenshot: 'on',
    video: 'on',
    trace: 'off',
  },
  projects: [
    {
      name: 'unidade-dois-demo',
      testMatch: DEMO_CASES.map(({ file }) => `**/${file}`),
      fullyParallel: false,
      workers: 1,
      use: { ...devices['Desktop Chrome'] },
    },
  ],
});
