// How the app signs in (W-42, taken over from Tarol Atlas). The host says at run time (GET /api/sign-in, WorkbookSignIn.BrowserSettings): without
// Entra ID the app calls the API as before (Development and the test site sign every request in themselves); with it the app
// signs in with Tarol-Svelte's Entra ID preset and passes its token provider to the client. One image serves both.
//
// The redirect URI is one fixed value, the site's root (`https://<host>/`, the one registered in Entra ID): the page to return
// to travels in the login's state (tarol-oidc keeps `returnTo` beside the PKCE verifier), never in the redirect URI. Whatever
// does not end signed in ends on the sign-in page, with Entra's refusal in plain words and a button to sign in.
import type { TokenProvider } from '@clorat/tarol-client';
import type { createOidc, Oidc } from '@clorat/tarol-oidc';
import type { entraId } from '@clorat/tarol-oidc/entra-id';

/** Entra ID's ids as the host names them: no secret, the browser login is a public client with PKCE. */
export interface EntraIdSettings {
    readonly tenantId: string;
    readonly clientId: string;
    readonly apiScope: string;
    readonly instance?: string;
}

/** What `/api/sign-in` answers. */
export interface SignInSettings {
    readonly entraId: EntraIdSettings | null;
}

/** The OIDC library, loaded only when Entra ID is configured (the app without it does not carry it). */
export interface OidcLibrary {
    readonly createOidc: typeof createOidc;
    readonly entraId: typeof entraId;
}

/** The signed-in person, for the menu's foot (AccountMenu). */
export interface Account {
    /** The name to show: the ID token's `name`, else `preferred_username`, else the user's id. */
    readonly user: string;
    /** Signs in again (an expired sign-in, another account), back to the current page. */
    readonly signIn: () => Promise<void>;
    readonly signOut: () => Promise<void>;
    /** Calls the listener when the sign-in ended by itself (Entra ID refused to renew it). Returns the unsubscribe. */
    readonly onEnded: (listener: () => void) => () => void;
}

/** Where the start-up sign-in ended; the app shows its pages only `off` or `signed-in`. */
export type SignInState =
    /** No Entra ID: the host signs the requests in, the app calls without a token. */
    | { readonly kind: 'off' }
    /** The browser is on its way to Entra ID (a silent restore or a login). */
    | { readonly kind: 'redirecting' }
    | { readonly kind: 'signed-in'; readonly tokens: TokenProvider; readonly account: Account }
    /** Entra ID refused or could not be reached: `error` is its OAuth error code (`access_denied`, `offline` …). */
    | { readonly kind: 'signed-out'; readonly error: string | null; readonly signIn: () => Promise<void> };

const off: SignInSettings = { entraId: null };

// what a silent restore (`prompt=none`) answers when Entra needs the person (OpenID Connect Core §3.1.2.6): no session, a
// consent not yet given, an account to choose; each starts a login, where Entra asks. Only other errors end signed out
const interactive = new Set([
    'login_required',
    'interaction_required',
    'consent_required',
    'account_selection_required',
]);

/** Reads the host's sign-in settings; a host that does not answer them (an older one) has no Entra ID. */
export async function readSignIn(fetcher: typeof fetch = fetch): Promise<SignInSettings> {
    const response = await fetcher('/api/sign-in');
    if (!response.ok) return off;
    return (await response.json()) as SignInSettings;
}

async function loadOidc(): Promise<OidcLibrary> {
    const [core, preset] = await Promise.all([import('@clorat/tarol-oidc'), import('@clorat/tarol-oidc/entra-id')]);
    return { createOidc: core.createOidc, entraId: preset.entraId };
}

/** The one redirect URI, registered in Entra ID: the site's root, whatever page the app was opened on. */
export function redirectUri(here: URL): string {
    return new URL('/', here.origin).href;
}

/** The page to come back to after the login: path, query and the hash route (`/#/runs/<id>/fill`). */
function pageOf(here: URL): string {
    return here.pathname + here.search + here.hash;
}

function nameOf(oidc: Oidc): string {
    const session = oidc.session();
    if (!session) return '';
    const { name, preferred_username: username } = session.claims;
    if (typeof name === 'string' && name !== '') return name;
    if (typeof username === 'string' && username !== '') return username;
    return session.subject;
}

/**
 * Signs in when the settings name Entra ID, else `off` (nothing is loaded, the client calls without a token). At start-up:
 * takes the callback of a login, else restores the session (a silent redirect); a silent restore that finds no session at
 * Entra starts a login, any other refusal ends signed out with Entra's error.
 */
export async function signIn(
    settings: SignInSettings,
    here: URL,
    load: () => Promise<OidcLibrary> = loadOidc,
): Promise<SignInState> {
    const entra = settings.entraId;
    if (!entra) return { kind: 'off' };
    const library = await load();
    const root = redirectUri(here);
    const oidc = library.createOidc(
        library.entraId({
            tenantId: entra.tenantId,
            clientId: entra.clientId,
            apiScope: entra.apiScope,
            redirectUri: root,
            postLogoutRedirectUri: root,
            ...(entra.instance ? { instance: entra.instance } : {}),
        }),
    );
    try {
        return await start(oidc, here);
    } catch {
        // discovery or the token request failed outright (the network, a refused CORS request, an unexpected answer): the
        // landing page with the button, never a blank page or an app without a token
        return {
            kind: 'signed-out',
            error: 'start_failed',
            signIn: () => oidc.login({ returnTo: pageOf(here), prompt: 'select_account' }),
        };
    }
}

async function start(oidc: Oidc, here: URL): Promise<SignInState> {
    // the callback's URL is replaced by the page the login started from (tarol-oidc does it), so a reload does not repeat it
    const result = await oidc.handleRedirect(here.href);
    const page = result.kind === 'none' ? pageOf(here) : result.returnTo;
    // the button: lets the person choose the account (one without a Workbook role, then one with)
    const login = (): Promise<void> => oidc.login({ returnTo: page, prompt: 'select_account' });
    if (result.kind === 'signed-in') {
        const account: Account = {
            user: nameOf(oidc),
            signIn: () => oidc.login({ returnTo: pageOf(new URL(location.href)), prompt: 'select_account' }),
            signOut: () => oidc.logout(),
            onEnded: (listener) =>
                oidc.subscribe(() => {
                    if (oidc.session() === null) listener();
                }),
        };
        return { kind: 'signed-in', tokens: oidc.provider, account };
    }
    if (result.kind === 'signed-out') {
        if (interactive.has(result.error)) {
            await oidc.login(page);
            return { kind: 'redirecting' };
        }
        return { kind: 'signed-out', error: result.error, signIn: login };
    }
    if ((await oidc.restore(page)) === 'offline') return { kind: 'signed-out', error: 'offline', signIn: login };
    return { kind: 'redirecting' };
}

// Entra's OAuth error codes (RFC 6749 §4.1.2.1, OpenID Connect Core §3.1.2.6) and tarol-oidc's own, each with a sentence
const explained = new Set([
    'access_denied',
    'consent_required',
    'invalid_client',
    'invalid_request',
    'invalid_scope',
    'unauthorized_client',
    'unsupported_response_type',
    'server_error',
    'temporarily_unavailable',
    'invalid_response',
    'state_mismatch',
    'offline',
    'start_failed',
]);

/** The message id that says a sign-in error in plain words; codes without their own sentence share one that names them. */
export function signInMessage(error: string | null): string {
    if (error === null) return 'signin.intro';
    return explained.has(error) ? `signin.error.${error}` : 'signin.error.other';
}

/** What `/api/me` answered, as far as the gate needs it. */
export interface MeRead {
    readonly ready: boolean;
    readonly value: { readonly roles: readonly string[] } | undefined;
    readonly violation: { readonly kind: string; readonly code?: string } | undefined;
}

/**
 * Whether a person signed in with Entra ID may see the app's pages: `expired` when the API didn't take the token (401) before
 * it ever answered. Once it has, a 401 leaves the page as it is (typed text, a half-filled checklist): the menu asks then.
 * `no-role` when the account has neither `admin` nor `worker` (no roles, or 403), else `ok` (also while `/api/me` loads).
 */
export function access(me: MeRead): 'ok' | 'expired' | 'no-role' {
    const code = me.violation?.kind === 'error' ? me.violation.code : undefined;
    if (code === 'Auth.Required') return me.value === undefined ? 'expired' : 'ok';
    if (code === 'Auth.Forbidden') return 'no-role';
    if (me.ready && me.value?.roles.length === 0) return 'no-role';
    return 'ok';
}
