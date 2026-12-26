import { svelte } from '@sveltejs/vite-plugin-svelte';
import type { Plugin } from 'vite';
import { defineConfig } from 'vitest/config';

// No chunk may pass 500 kB minified (Vite's own warning size, which only warns): the build fails, so CI does. Taken over from
// Tarol Atlas, where the main chunk once went past it unnoticed.
export const chunkBudget = 500_000;
export function budget(limit = chunkBudget): Plugin {
    return {
        name: 'chunk-budget',
        generateBundle(_, bundle) {
            for (const out of Object.values(bundle)) {
                if (out.type !== 'chunk') continue;
                const size = new TextEncoder().encode(out.code).length;
                if (size > limit) {
                    this.error(
                        `${out.fileName} is ${(size / 1000).toFixed(2)} kB, over the ${String(limit / 1000)} kB budget`,
                    );
                }
            }
        },
    };
}

// In development /api is proxied to Workbook.Host (WORKBOOK_API, default http://localhost:5080), so the app calls its own origin,
// as it will when the host serves it; /sign-in-codes (a release's code by e-mail, W-47) and /tarol too, where the host serves a photo's signed link (/tarol/files/…). The chunk budget can be lowered (CHUNK_BUDGET) to prove it fails a build.
const api = process.env['WORKBOOK_API'] ?? 'http://localhost:5080';
const proxy = { '/api': api, '/sign-in-codes': api, '/tarol': api };
const limit = Number(process.env['CHUNK_BUDGET'] ?? chunkBudget);

export default defineConfig({
    plugins: [svelte(), budget(limit)],
    base: './',
    build: {
        target: 'es2022',
        outDir: 'dist',
        emptyOutDir: true,
        // the framework (Svelte, Tarol-Svelte) in a chunk of its own: it changes with a Tarol release, the app with every
        // feature, so the browser keeps it cached. D-83: the code generated from the model (its manifest, texts and typed
        // client) in another, so the app's own code stays small; each chunk keeps the budget
        rolldownOptions: {
            output: {
                codeSplitting: {
                    groups: [
                        // the sign-in with Entra ID on its own: loaded only where the host names a directory (W-42)
                        { name: 'signin', test: /node_modules.*(tarol-oidc|oauth4webapi)/, priority: 1 },
                        // IT's page (W-47), loaded only when it is opened
                        { name: 'admin', test: /node_modules.*tarol-admin/, priority: 1 },
                        { name: 'framework', test: /node_modules/ },
                        { name: 'model', test: /src[\\/]lib[\\/](tarol[\\/]|api\.ts)/ },
                    ],
                },
            },
        },
    },
    server: { port: 5174, strictPort: true, proxy },
    preview: { port: 5174, strictPort: true, proxy },
    test: { include: ['src/**/*.test.ts'] },
});
