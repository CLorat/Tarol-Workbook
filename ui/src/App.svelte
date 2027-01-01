<!--
  @component
  Workbook over the generated client: ScreenApp from the model's screens (the runs and checklists lists, their detail pages
  and command forms), with the app's own pages: the worker's start page (home), filling in a run, and the admin's editor.
  The route is the URL's hash (#/start, #/runs/<id>/fill).
-->
<script lang="ts">
    import { createClient, type TokenProvider } from '@clorat/tarol-client';
    import { ScreenApp } from '@clorat/tarol-components';
    import { getMessages } from '@clorat/tarol-design';
    import { query, setTarol } from '@clorat/tarol-svelte';
    import { requests, rules, shapes, type Answer, type RunId } from './lib/api';
    import AccountMenu from './lib/AccountMenu.svelte';
    import AssetPage from './lib/AssetPage.svelte';
    import Assets from './lib/Assets.svelte';
    import AssetTypePage from './lib/AssetTypePage.svelte';
    import AssetTypes from './lib/AssetTypes.svelte';
    import ChecklistView from './lib/ChecklistView.svelte';
    import Editor from './lib/Editor.svelte';
    import History from './lib/History.svelte';
    import NavIcon from './lib/NavIcon.svelte';
    import { createOffline, setOffline } from './lib/offline.svelte';
    import Release from './lib/Release.svelte';
    import Runner from './lib/Runner.svelte';
    import RunPdfLink from './lib/RunPdfLink.svelte';
    import RunSummary from './lib/RunSummary.svelte';
    import { access, type Account } from './lib/signin';
    import SignInPage from './lib/SignInPage.svelte';
    import Start from './lib/Start.svelte';
    import TestPolicyEditor from './lib/TestPolicyEditor.svelte';
    import ValueListsEditor from './lib/ValueListsEditor.svelte';
    import { parseDefinition } from './lib/checklist';
    import { app } from './lib/tarol/screens';
    import { en as texts } from './lib/tarol/messages';

    // with Entra ID (W-42) the signed-in person's tokens; without, the host signs the requests in (Development, the test site)
    const { tokens, account }: { tokens?: TokenProvider | undefined; account?: Account | undefined } = $props();
    // same origin: the generated paths start with /api
    // svelte-ignore state_referenced_locally
    const client = createClient({ baseUrl: '', ...(tokens ? { tokens } : {}) });
    setTarol(client);
    // the worker's answers wait in the outbox when the network is gone (W-35); it is the signed-in person's
    let person: string | null = null;
    const offline = createOffline(client, () => person);
    setOffline(offline);
    const t = getMessages();
    // values on the generated pages: dates as yyyy-mm-dd (en-CA writes them so), times on a 24-hour clock
    const locale = 'en-CA';
    const notation = { dateTime: { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23' } } as const;
    // the caller's roles decide which screens and commands are offered (the server decides what is allowed)
    const me = query<{ subject: string | null; actor: { id: string }; tenant: string | null; roles: string[] }>(() =>
        requests.tarolMe(),
    );
    // once it is known who is signed in: what the phone kept for them (a closed tab, a restart) is read and sent
    $effect(() => {
        const who = me.value;
        const scope = who ? `${who.tenant ?? '-'}/${who.subject ?? who.actor.id}` : null;
        if (scope === null || scope === person) return;
        person = scope;
        void offline.load();
    });
    const roles = $derived(me.value?.roles ?? []);
    const self = $derived(account && me.value ? { id: me.value.actor.id, name: account.user } : undefined);
    // with Entra ID: an account without a role, or a token the API never took, shows the sign-in page instead of empty lists
    const gate = $derived(account ? access(me) : 'ok');
    // a sign-in that ran out later leaves the page as it is, with what was typed, and the menu's foot asks to sign in again
    let ended = $state(false);
    $effect(() => account?.onEnded(() => (ended = true)));
    const expired = $derived(ended || offline.needsSignIn);
    const signInAgain = $derived(account ? () => void account.signIn() : undefined);

    function signOut(): void {
        // what waits is kept for this person only (the outbox's scope), so nobody else can send it from this phone
        if (offline.entries.length > 0 && !confirm(t('signin.outWaiting'))) return;
        void account?.signOut();
    }
    const admin = $derived(roles.includes('admin'));
    const worker = $derived(roles.includes('worker'));
    const it = $derived(roles.includes('it'));
    // somebody from IT without another role has one page: the start page would only be refused
    const home = $derived(it && !admin && !worker ? '/test-policy' : '/start');

    // the menu can be closed to its icons beside the page; a phone's menu is AppShell's own, behind the header's button
    let navClosed = $state(false);
    let route = $state(location.hash);
    const current = $derived(route === '' || route === '#/' ? `#${home}` : route);
    $effect(() => {
        const hash = (): void => {
            route = location.hash;
            scrollTo({ top: 0 });
        };
        addEventListener('hashchange', hash);
        return () => {
            removeEventListener('hashchange', hash);
        };
    });

    function text(view: Readonly<Record<string, unknown>>, field: string): string {
        const value = view[field];
        return typeof value === 'string' ? value : '';
    }
</script>

{#snippet startPage()}<Start person={account?.user} />{/snippet}
{#snippet fillPage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<Runner id={params['id'] ?? ''} onsignin={signInAgain} />{/key}
{/snippet}
{#snippet editPage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<Editor id={params['id'] ?? ''} />{/key}
{/snippet}
{#snippet releasePage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<Release
            id={params['id'] ?? ''}
            subject={me.value?.subject ?? me.value?.actor.id ?? null}
        />{/key}
{/snippet}
{#snippet policyPage()}<TestPolicyEditor />{/snippet}
{#snippet assetsPage()}<Assets {admin} {locale} />{/snippet}
{#snippet assetPage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<AssetPage id={params['id'] ?? ''} {admin} {locale} />{/key}
{/snippet}
{#snippet assetTypesPage()}<AssetTypes />{/snippet}
{#snippet assetTypePage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<AssetTypePage id={params['id'] ?? ''} />{/key}
{/snippet}
{#snippet listsPage()}<ValueListsEditor />{/snippet}
{#snippet icon(name: string)}<NavIcon {name} />{/snippet}

{#snippet runAside(view: Readonly<Record<string, unknown>>)}
    {@const id = text(view, 'id')}
    <div class="aside">
        {#if view['state'] === 'InProgress' && worker}
            <a class="link primary" href={`#/runs/${id}/fill`}>{t('detail.fill')}</a>
        {/if}
        <RunPdfLink class="link" run={id as RunId} label={t('detail.pdf')} />
        <RunPdfLink class="link" run={id as RunId} trail label={t('detail.pdfChanges')} />
    </div>
{/snippet}
{#snippet checklistAside(view: Readonly<Record<string, unknown>>)}
    {#if admin && view['state'] !== 'Retired'}
        <div class="aside">
            <a class="link primary" href={`#/checklists/${text(view, 'id')}/edit`}>{t('detail.edit')}</a>
            {#if view['inTest'] === true}
                <a class="link" href={`#/checklists/${text(view, 'id')}/release`}>{t('detail.release')}</a>
            {/if}
        </div>
    {/if}
    {#if admin}<History id={text(view, 'id')} {locale} {self} />{/if}
{/snippet}
{#snippet answersValue(value: unknown, field: string, view: Readonly<Record<string, unknown>>)}
    {@const definition = parseDefinition(text(view, 'definition'))}
    {#if field === 'answers' && definition.summary}<RunSummary run={text(view, 'id') as RunId} />{/if}
    <ChecklistView {definition} answers={field === 'answers' ? (value as Answer[]) : []} />
{/snippet}
{#snippet definitionValue(value: unknown)}
    <ChecklistView definition={parseDefinition(typeof value === 'string' ? value : '')} />
{/snippet}
{#snippet draftValue(value: unknown)}
    <pre class="draft">{typeof value === 'string' ? value : ''}</pre>
{/snippet}

{#snippet accountMenu(closed: boolean)}
    {#if account}
        <AccountMenu
            user={account.user}
            {expired}
            {closed}
            onsignin={() => void account.signIn()}
            onsignout={signOut}
        />
    {/if}
{/snippet}

{#if account && gate !== 'ok'}
    <SignInPage
        message={gate === 'expired' ? t('signin.expired') : t('signin.noRole')}
        user={gate === 'no-role' ? account.user : undefined}
        signInLabel={gate === 'expired' ? t('signin.again') : t('signin.other')}
        onsignin={signInAgain}
        onsignout={signOut}
    />
{:else}
    <ScreenApp
        {app}
        api={{ requests, rules, shapes }}
        {roles}
        {texts}
        {locale}
        {notation}
        title={t('app.title')}
        navLabel={t('app.nav')}
        {home}
        routes={{
            '/start': startPage,
            '/runs/:id/fill': fillPage,
            '/checklists/:id/edit': editPage,
            '/checklists/:id/release': releasePage,
            '/assets': assetsPage,
            '/assets/:id': assetPage,
            // a worker has no business there: the server refuses every change, and the page would only offer what it refuses
            ...(admin ? { '/asset-types': assetTypesPage, '/asset-types/:id': assetTypePage } : {}),
            '/value-lists': listsPage,
            '/test-policy': policyPage,
        }}
        asides={{ runDetails: runAside, checklistDetails: checklistAside }}
        values={{
            'runDetails.answers': answersValue,
            'runDetails.definition': definitionValue,
            'checklistDetails.definition': definitionValue,
            'checklistDetails.candidateDefinition': definitionValue,
            'checklistDetails.draft': draftValue,
        }}
        {icon}
        navFoot={account ? accountMenu : undefined}
        bind:navClosed
    >
        {#snippet navHead()}
            <a class="wb-brand" href="#/" aria-label={t('app.title')}>
                <img src="./logo.svg" alt="" width="36" height="36" />
                <span class="wb-brand-name">{t('app.title')}</span>
            </a>
        {/snippet}
        {#snippet nav()}
            {#if worker}
                <li>
                    <a href="#/start" aria-current={current === '#/start' ? 'page' : undefined}>
                        <span class="t-nav-icon" aria-hidden="true"><NavIcon name="start" /></span><span
                            class="t-nav-label"
                        >
                            {t('start.title')}
                        </span>
                    </a>
                </li>
            {/if}
            {#if admin}
                <li>
                    <a href="#/value-lists" aria-current={current === '#/value-lists' ? 'page' : undefined}>
                        <span class="t-nav-icon" aria-hidden="true"><NavIcon name="lists" /></span><span
                            class="t-nav-label"
                        >
                            {t('lists.title')}
                        </span>
                    </a>
                </li>
            {/if}
            {#if it}
                <li>
                    <a href="#/test-policy" aria-current={current === '#/test-policy' ? 'page' : undefined}>
                        <span class="t-nav-icon" aria-hidden="true"><NavIcon name="test" /></span><span
                            class="t-nav-label"
                        >
                            {t('policy.title')}
                        </span>
                    </a>
                </li>
            {/if}
        {/snippet}
    </ScreenApp>
{/if}

<style>
    .aside {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        margin-bottom: 1rem;
    }
    /* :global: the PDF links are RunPdfLink's anchors */
    .aside :global(.link) {
        display: inline-flex;
        justify-content: center;
        align-items: center;
        min-height: 44px;
        padding: 0 1rem;
        border-radius: 8px;
        border: 2px solid var(--t-color-accent);
        color: var(--t-color-accent);
        text-decoration: none;
        font-weight: 600;
    }
    .aside :global(.link.primary) {
        background: var(--t-color-accent);
        color: var(--t-color-accent-fg);
    }
    .draft {
        white-space: pre-wrap;
        font-size: 13px;
        background: var(--t-color-bg-subtle);
        padding: 0.5rem;
        border-radius: 6px;
        max-height: 24rem;
        overflow: auto;
    }
</style>
