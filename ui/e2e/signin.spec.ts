// W-42: the sign-in with Entra ID switched on, against a fake Entra ID (Playwright routes: the host's /api/sign-in names it,
// its discovery, authorize and token endpoints answer as Entra does). The Development host signs every request in itself, so
// the API answers whatever token comes; /api/me is faked where the account must have no role. Screenshots go to test-results/.
import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page, type Route } from '@playwright/test';

const tenant = '0b6a3f1e-5c2d-4e8f-9a7b-1c2d3e4f5a6b';
const login = 'https://login.fake.test/';
const issuer = `${login}${tenant}/v2.0`;
const root = 'http://127.0.0.1:5174/';
const cors = { 'access-control-allow-origin': '*', 'access-control-allow-headers': '*' };

interface Fake {
    /** The `redirect_uri` of every authorize request, in order. */
    readonly redirects: string[];
}

const b64 = (value: object): string => Buffer.from(JSON.stringify(value)).toString('base64url');

/**
 * Entra ID with Workbook's registration: `answer` decides what the authorize endpoint sends back to the redirect URI for a
 * request with or without `prompt=none` (an error code, or `code` for a sign-in).
 */
async function fakeEntra(page: Page, answer: (silent: boolean) => string, roles = ['worker']): Promise<Fake> {
    const fake: Fake = { redirects: [] };
    let nonce = '';
    await page.route('**/api/sign-in', (route) =>
        route.fulfill({
            json: {
                entraId: {
                    tenantId: tenant,
                    clientId: 'workbook',
                    apiScope: 'api://workbook/access_as_user',
                    instance: login,
                },
            },
        }),
    );
    await page.route(`${login}**`, async (route) => {
        const request = route.request();
        const url = new URL(request.url());
        if (request.method() === 'OPTIONS') return route.fulfill({ status: 204, headers: cors });
        if (url.pathname.endsWith('/.well-known/openid-configuration'))
            return route.fulfill({
                headers: cors,
                json: {
                    issuer,
                    authorization_endpoint: `${login}${tenant}/oauth2/v2.0/authorize`,
                    token_endpoint: `${login}${tenant}/oauth2/v2.0/token`,
                    end_session_endpoint: `${login}${tenant}/oauth2/v2.0/logout`,
                    jwks_uri: `${login}${tenant}/discovery/v2.0/keys`,
                    response_types_supported: ['code'],
                    id_token_signing_alg_values_supported: ['RS256'],
                },
            });
        if (url.pathname.endsWith('/authorize')) {
            if (request.method() === 'HEAD') return route.fulfill({ status: 200, headers: cors });
            fake.redirects.push(url.searchParams.get('redirect_uri') ?? '');
            nonce = url.searchParams.get('nonce') ?? '';
            const back = new URL(url.searchParams.get('redirect_uri') ?? root);
            back.searchParams.set('state', url.searchParams.get('state') ?? '');
            const what = answer(url.searchParams.get('prompt') === 'none');
            back.searchParams.set(what === 'code' ? 'code' : 'error', what === 'code' ? 'the-code' : what);
            return route.fulfill({ status: 302, headers: { location: back.href } });
        }
        if (url.pathname.endsWith('/token')) {
            const now = Math.floor(Date.now() / 1000);
            const claims = {
                iss: issuer,
                aud: 'workbook',
                sub: 'pairwise',
                oid: '7d1c9e2a-0000-4000-8000-000000000001',
                tid: tenant,
                name: 'Ada Lovelace',
                preferred_username: 'ada@nordwind.example',
                roles,
                nonce,
                iat: now,
                exp: now + 3600,
            };
            // no signature check: oauth4webapi takes the ID token of a token response over TLS as it is (OIDC Core 3.1.3.7)
            const idToken = `${b64({ alg: 'RS256', typ: 'JWT' })}.${b64(claims)}.c2ln`;
            return route.fulfill({
                headers: cors,
                json: { token_type: 'Bearer', access_token: 'access', expires_in: 3600, id_token: idToken },
            });
        }
        if (url.pathname.endsWith('/logout')) return route.fulfill({ status: 302, headers: { location: root } });
        return route.fulfill({ status: 404 });
    });
    return fake;
}

const shot = (page: Page, name: string) =>
    page.screenshot({ path: `test-results/signin-${name}.png`, animations: 'disabled' });

/** The paths of the API's requests that carried no token. */
function withoutToken(page: Page): string[] {
    const paths: string[] = [];
    page.on('request', (r) => {
        const { pathname } = new URL(r.url());
        if (
            pathname.startsWith('/api/') &&
            pathname !== '/api/sign-in' &&
            r.headers()['authorization'] !== 'Bearer access'
        )
            paths.push(pathname);
    });
    return paths;
}

test('without Entra ID the sign-in is not even loaded', async ({ page }) => {
    const scripts: string[] = [];
    page.on('request', (r) => {
        if (r.url().endsWith('.js')) scripts.push(r.url());
    });
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Start a checklist', level: 1 })).toBeVisible();
    expect(scripts.filter((s) => s.includes('/framework-'))).toHaveLength(1);
    expect(scripts.filter((s) => s.includes('/signin-'))).toEqual([]);
    await expect(page.getByRole('button', { name: 'Sign out' })).toHaveCount(0);
});

test('a refused sign-in shows why and a button, and nothing of the app', async ({ page }) => {
    const fake = await fakeEntra(page, (silent) => (silent ? 'login_required' : 'access_denied'));
    const api: string[] = [];
    page.on('request', (r) => {
        const { pathname } = new URL(r.url());
        if (pathname.startsWith('/api/') && pathname !== '/api/sign-in') api.push(pathname);
    });
    await page.goto('/index.html#/checklists');
    await expect(page.getByRole('heading', { name: 'Sign in to Workbook', level: 1 })).toBeVisible();
    await expect(page.getByRole('alert')).toContainText('not allowed to use Workbook');
    await expect(page.getByRole('button', { name: 'Sign in with Microsoft' })).toBeVisible();
    // the one registered address, whatever page was opened; the page is kept
    expect(fake.redirects).toEqual([root, root]);
    expect(page.url()).toBe(`${root}index.html#/checklists`);
    await expect(page.getByRole('navigation')).toHaveCount(0);
    expect(api).toEqual([]);
    await shot(page, 'refused');
});

test('an account without a role is told to ask for one', async ({ page }) => {
    await fakeEntra(page, () => 'code', []);
    await page.route('**/api/me', (route) =>
        route.fulfill({ json: { roles: [], subject: 'ada', tenant: tenant, actor: { id: 'ada' } } }),
    );
    await page.goto('/');
    await expect(page.getByRole('alert')).toContainText('has no Workbook role');
    await expect(page.getByText('Signed in as Ada Lovelace')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Sign in with another account' })).toBeVisible();
    await expect(page.getByRole('navigation')).toHaveCount(0);
});

test('a signed-in admin is back on the page they opened, with their name and a sign-out', async ({ page }) => {
    const fake = await fakeEntra(page, () => 'code', ['admin']);
    const bare = withoutToken(page);
    const library = page.waitForRequest(/\/signin-.*\.js$/);
    await page.goto('/#/checklists');
    await library;
    await expect(page.locator('tbody tr').first()).toBeVisible();
    expect(new URL(page.url()).hash).toBe('#/checklists');
    expect(fake.redirects).toEqual([root]);
    expect(bare).toEqual([]);
    await expect(page.getByText('Ada Lovelace')).toBeVisible();
    await shot(page, 'admin');
    // the menu closed to its icons keeps the sign-out, named by its label
    await page.getByRole('button', { name: 'Menu' }).click();
    await expect(page.getByText('Ada Lovelace')).toHaveCount(0);
    await shot(page, 'admin-closed');
    const axe = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(axe.violations.map((v) => v.id)).toEqual([]);
    await Promise.all([
        page.waitForRequest((r) => r.url().includes('/logout')),
        page.getByRole('button', { name: 'Sign out' }).click(),
    ]);
});

test.describe('on a phone', () => {
    test.use({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true });

    test('a sign-in that ends while a checklist is filled in loses nothing', async ({ page }) => {
        await fakeEntra(page, () => 'code');
        const bare = withoutToken(page);
        // another person used this phone before: the name comes from the sign-in all the same
        await page.addInitScript(() => {
            localStorage.setItem('workbook.name', 'Kim');
        });
        await page.goto('/');
        await page.getByRole('button', { name: /Outbound/ }).click();
        await expect(page.getByRole('textbox', { name: 'Your name' })).toHaveValue('Ada Lovelace');
        await page.getByLabel('Delivery note or reference').fill('TO-SIGNIN-1');
        await shot(page, 'start');
        await page.getByRole('button', { name: 'Start', exact: true }).click();
        await expect(page.getByRole('progressbar')).toBeVisible();
        const fillPage = page.url();

        // the API takes the token no longer
        const refuse = (route: Route) => route.fulfill({ status: 401, json: { status: 401, code: 'Auth.Required' } });
        await page.route('**/api/runs/**', refuse);
        await page.getByRole('button', { name: 'Yes', exact: true }).first().click();
        await expect(page.getByText('Your sign-in has expired. Your answers are kept on this phone')).toBeVisible();
        await expect(page.getByRole('progressbar')).toBeVisible();
        await shot(page, 'expired');

        // back on the same page, and the kept answer reaches the server
        await page.unroute('**/api/runs/**', refuse);
        const sent = page.waitForResponse((r) => r.url().endsWith('/answer-item') && r.ok());
        await page.getByRole('button', { name: 'Sign in again' }).first().click();
        await sent;
        expect(page.url()).toBe(fillPage);
        await expect(page.getByText('are kept on this phone')).toHaveCount(0);
        // the server's check across runs, which is no entry of the typed client, has the token too
        await page.locator('#item-pallets-loaded').getByRole('textbox').first().fill('1');
        await page.locator('#item-pallets-loaded').getByRole('button', { name: 'Save' }).click();
        await page.locator('[id="item-pallet.1.sscc"]').getByRole('textbox').first().fill('340123450000000017');
        await expect(page.getByText(/^Run TO-2026-0815 .* has this answer already/)).toBeVisible();
        // the account is at the menu's foot, on a phone in the menu the header's button opens
        await page.getByRole('button', { name: 'Menu' }).click();
        await expect(page.getByText('Ada Lovelace', { exact: true })).toBeVisible();
        await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
        await shot(page, 'phone-menu');
        expect(bare).toEqual([]);
    });
});
