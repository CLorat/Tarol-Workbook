import { defineConfig, devices } from '@playwright/test';
import { resolve } from 'node:path';

// End-to-end tests on the real backend: Workbook.Host on the in-memory store, seeded with seed/checklists.json (the seed runs
// before the host listens, so /api/me answering means the data is in), and the built app (`vite preview`, which proxies /api
// to the host). The host's AI is e2e/fake-ai.ts, a stand-in on loopback, as is
// the mail server e2e/fake-mail.ts, which a test sets in the app as IT does. PW_CHROMIUM points at a preinstalled Chromium where this Playwright version's browsers are not installed.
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
            command: 'node --experimental-strip-types --no-warnings e2e/fake-ai.ts',
            port: 5099,
            reuseExistingServer: false,
        },
        {
            command: 'node --experimental-strip-types --no-warnings e2e/fake-mail.ts',
            port: 5026,
            reuseExistingServer: false,
        },
        {
            command: 'dotnet run --project ../net/Workbook.Host',
            env: {
                ASPNETCORE_ENVIRONMENT: 'Development',
                ASPNETCORE_URLS: 'http://127.0.0.1:5080',
                Workbook__Seed: resolve(import.meta.dirname, '../seed/checklists.json'),
                Workbook__Ai__Endpoint: 'http://127.0.0.1:5099',
                Workbook__Ai__Model: 'e2e',
                Workbook__Ai__Key: 'e2e-key',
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
