import { defineConfig, devices } from '@playwright/test';
import { resolve } from 'node:path';

// End-to-end tests on the real backend: Workbook.Host on the in-memory store, seeded with seed/checklists.json (the seed runs
// before the host listens, so /api/me answering means the data is in), and the built app (`vite preview`, which proxies /api
// to the host). PW_CHROMIUM points at a preinstalled Chromium where this Playwright version's browsers are not installed.
const executablePath = process.env['PW_CHROMIUM'];

export default defineConfig({
    testDir: 'e2e',
    fullyParallel: false,
    workers: 1,
    forbidOnly: !!process.env['CI'],
    timeout: 60_000,
    reporter: 'list',
    use: {
        baseURL: 'http://127.0.0.1:5174',
        ...devices['Desktop Chrome'],
        viewport: { width: 1440, height: 900 },
        launchOptions: executablePath ? { executablePath } : {},
        trace: 'off',
    },
    webServer: [
        {
            command: 'dotnet run --project ../net/Workbook.Host',
            env: {
                ASPNETCORE_ENVIRONMENT: 'Development',
                ASPNETCORE_URLS: 'http://127.0.0.1:5080',
                Workbook__Seed: resolve(import.meta.dirname, '../seed/checklists.json'),
            },
            url: 'http://127.0.0.1:5080/api/me',
            timeout: 240_000,
            reuseExistingServer: false,
            stdout: 'ignore',
            stderr: 'pipe',
        },
        {
            command: 'pnpm build && pnpm preview --host 127.0.0.1',
            url: 'http://127.0.0.1:5174',
            timeout: 120_000,
            reuseExistingServer: false,
        },
    ],
});
