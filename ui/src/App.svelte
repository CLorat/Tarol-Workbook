<!--
  @component
  Workbook over the generated client: ScreenApp from the model's screens (the runs and checklists lists, their detail pages
  and command forms), with the app's own pages: the worker's start page (home), filling in a run, and the admin's editor.
  The route is the URL's hash (#/start, #/runs/<id>/fill).
-->
<script lang="ts">
    import { createClient } from '@clorat/tarol-client';
    import { ScreenApp, type ReadShape, type Shapes } from '@clorat/tarol-components';
    import { getMessages } from '@clorat/tarol-design';
    import { query, setTarol } from '@clorat/tarol-svelte';
    import { requests, rules, shapes, type Answer } from './lib/api';
    import ChecklistView from './lib/ChecklistView.svelte';
    import Editor from './lib/Editor.svelte';
    import NavIcon from './lib/NavIcon.svelte';
    import Runner from './lib/Runner.svelte';
    import Start from './lib/Start.svelte';
    import ValueListsEditor from './lib/ValueListsEditor.svelte';
    import { parseDefinition } from './lib/checklist';
    import { app } from './lib/tarol/screens';
    import { en as texts } from './lib/tarol/messages';

    // same origin: the generated paths start with /api; the host signs the requests in (Development, the test site)
    // tarol-codegen writes a file view's shape without fields, which tarol-components' Shapes requires; screens read no
    // file view, so they get the reads that have fields (upstream-suggestions WS-18)
    const screenShapes: Shapes = {
        ...shapes,
        reads: Object.fromEntries(
            Object.entries(shapes.reads).flatMap(([name, read]): [string, ReadShape][] =>
                'fields' in read ? [[name, read]] : [],
            ),
        ),
    };
    const client = createClient({ baseUrl: '' });
    setTarol(client);
    const t = getMessages();
    // values on the generated pages: dates as yyyy-mm-dd (en-CA writes them so), times on a 24-hour clock
    const locale = 'en-CA';
    const notation = { dateTime: { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23' } } as const;
    // the caller's roles decide which screens and commands are offered (the server decides what is allowed)
    const me = query<{ roles: string[] }>(() => requests.tarolMe());
    const roles = $derived(me.value?.roles ?? []);
    const admin = $derived(roles.includes('admin'));
    const worker = $derived(roles.includes('worker'));

    // on a phone the menu is a drawer, closed so the checklist starts at the top; it closes again after a choice
    const phone = matchMedia('(max-width: 40rem)');
    let navClosed = $state(phone.matches);
    let route = $state(location.hash);
    const current = $derived(route === '' || route === '#/' ? '#/start' : route);
    $effect(() => {
        const hash = (): void => {
            route = location.hash;
            if (phone.matches) navClosed = true;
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

{#snippet startPage()}<Start />{/snippet}
{#snippet fillPage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<Runner id={params['id'] ?? ''} />{/key}
{/snippet}
{#snippet editPage(params: Readonly<Record<string, string>>)}
    {#key params['id']}<Editor id={params['id'] ?? ''} />{/key}
{/snippet}
{#snippet listsPage()}<ValueListsEditor />{/snippet}
{#snippet icon(name: string)}<NavIcon {name} />{/snippet}

{#snippet runAside(view: Readonly<Record<string, unknown>>)}
    {@const id = text(view, 'id')}
    <div class="aside">
        {#if view['state'] === 'InProgress' && worker}
            <a class="link primary" href={`#/runs/${id}/fill`}>{t('detail.fill')}</a>
        {/if}
        <a class="link" href={`/api/runs/${encodeURIComponent(id)}/pdf`} download>{t('detail.pdf')}</a>
        <a class="link" href={`/api/runs/${encodeURIComponent(id)}/pdf?trail=true`} download>
            {t('detail.pdfChanges')}
        </a>
    </div>
{/snippet}
{#snippet checklistAside(view: Readonly<Record<string, unknown>>)}
    {#if admin && view['state'] !== 'Retired'}
        <div class="aside">
            <a class="link primary" href={`#/checklists/${text(view, 'id')}/edit`}>{t('detail.edit')}</a>
        </div>
    {/if}
{/snippet}
{#snippet answersValue(value: unknown, field: string, view: Readonly<Record<string, unknown>>)}
    <ChecklistView
        definition={parseDefinition(text(view, 'definition'))}
        answers={field === 'answers' ? (value as Answer[]) : []}
    />
{/snippet}
{#snippet definitionValue(value: unknown)}
    <ChecklistView definition={parseDefinition(typeof value === 'string' ? value : '')} />
{/snippet}
{#snippet draftValue(value: unknown)}
    <pre class="draft">{typeof value === 'string' ? value : ''}</pre>
{/snippet}

<ScreenApp
    {app}
    api={{ requests, rules, shapes: screenShapes }}
    {roles}
    {texts}
    {locale}
    {notation}
    title={t('app.title')}
    navLabel={t('app.nav')}
    home="/start"
    routes={{
        '/start': startPage,
        '/runs/:id/fill': fillPage,
        '/checklists/:id/edit': editPage,
        '/value-lists': listsPage,
    }}
    asides={{ runDetails: runAside, checklistDetails: checklistAside }}
    values={{
        'runDetails.answers': answersValue,
        'runDetails.definition': definitionValue,
        'checklistDetails.definition': definitionValue,
        'checklistDetails.draft': draftValue,
    }}
    {icon}
    bind:navClosed
>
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
    {/snippet}
</ScreenApp>

<style>
    .aside {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        margin-bottom: 1rem;
    }
    .link {
        display: inline-flex;
        justify-content: center;
        align-items: center;
        min-height: 44px;
        padding: 0 1rem;
        border-radius: 8px;
        border: 2px solid var(--t-color-accent, #b4500a);
        color: var(--t-color-accent, #b4500a);
        text-decoration: none;
        font-weight: 600;
    }
    .link.primary {
        background: var(--t-color-accent, #b4500a);
        color: #fff;
    }
    .draft {
        white-space: pre-wrap;
        font-size: 13px;
        background: #f4f5f7;
        padding: 0.5rem;
        border-radius: 6px;
        max-height: 24rem;
        overflow: auto;
    }
</style>
