<!--
  @component
  The worker's start page on a phone: the checklists they have started and not completed, then the published checklists
  to choose from (found by title or customer), and those with a version in test, for a test run (W-45). Choosing one asks for the delivery's reference and the worker's name (this
  phone remembers the name) and starts it.
-->
<script lang="ts">
    import { Button, getMessages, ScanInput, Spinner, TextField } from '@clorat/tarol-design';
    import { action, list, query } from '@clorat/tarol-svelte';
    import {
        requests,
        type ChecklistDetails,
        type ChecklistId,
        type ChecklistsRow,
        type RunsRow,
        type ValueListsView,
    } from './api';
    import { fits, parseDefinition, problems, readLists, textRules, withValues } from './checklist';

    const { person }: { person?: string | undefined } = $props();
    const t = getMessages();
    const nameKey = 'workbook.name';

    const checklists = list<ChecklistsRow>(() => requests.checklists({ state: 'Published', limit: 200 }));
    const open = list<RunsRow>(() => requests.runs({ state: 'InProgress', limit: 50 }));
    const inTest = list<ChecklistsRow>(() => requests.checklists({ inTest: true, limit: 200 }));
    const start = action(requests.startRun);
    const startTest = action(requests.startTestRun);
    // the tenant's value lists (W-27, W-33): a run copies the values it needs when it starts, and the server reads them itself
    const listsView = query<ValueListsView>(() => requests.valueListsView());
    const named = $derived(readLists(listsView.value?.source ?? '').lists);

    let filter = $state('');
    let chosen = $state<ChecklistsRow | null>(null);
    // whether what is started tries out the version in test
    let testing = $state(false);
    const starting = $derived(testing ? startTest : start);
    let reference = $state('');
    let performedBy = $state(readName());
    let wrong = $state<string | null>(null);

    // what the chosen checklist says its reference looks like (Reference is like "LS-99999"): the server refuses another
    const details = query<ChecklistDetails>(() =>
        chosen ? requests.checklistDetails({ checklist: chosen.id as ChecklistId }) : null,
    );
    const wanted = $derived.by(() => {
        const source = testing ? details.value?.candidateDefinition : details.value?.definition;
        const reference = source ? parseDefinition(source).reference : undefined;
        return reference ? withValues(reference, named) : undefined;
    });
    const rules = $derived(wanted ? textRules(wanted) : []);
    // the reference as it is sent: in capitals when the checklist says so
    const sent = $derived(wanted?.capitals ? reference.trim().toUpperCase() : reference.trim());

    const shown = $derived(matching(checklists.items));
    const shownInTest = $derived(matching(inTest.items));

    function matching(items: readonly ChecklistsRow[]): ChecklistsRow[] {
        const words = filter.trim().toLowerCase().split(/\s+/).filter(Boolean);
        return items.filter((c) => {
            const text = `${c.title} ${c.customer ?? ''}`.toLowerCase();
            return words.every((w) => text.includes(w));
        });
    }

    // the signed-in person's name (Entra ID, W-42) before the one this phone remembers, which may be a colleague's
    function readName(): string {
        if (person) return person;
        try {
            return localStorage.getItem(nameKey) ?? '';
        } catch {
            return '';
        }
    }

    function choose(row: ChecklistsRow, test = false): void {
        chosen = row;
        testing = test;
        reference = '';
        wrong = null;
        start.reset();
        startTest.reset();
        scrollTo({ top: 0 });
    }

    async function go(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        if (!chosen) return;
        wrong = null;
        if (wanted && !fits(wanted, sent)) {
            const found = problems(wanted, sent);
            wrong = found.includes('check')
                ? t('run.invalidCheck')
                : found.includes('list') && wanted.list
                  ? t('run.notInList', { list: wanted.list.name })
                  : t('run.invalidText', { rules: rules.join(', ') });
            return;
        }
        const result = await starting.run({
            checklist: chosen.id as ChecklistId,
            reference: sent,
            performedBy: performedBy.trim(),
        });
        if (result?.ok) {
            try {
                localStorage.setItem(nameKey, performedBy.trim());
            } catch {
                // a phone without storage asks again next time
            }
            location.hash = `#/runs/${result.value.id}/fill`;
        }
    }
</script>

<section class="start">
    {#if chosen}
        <form class="card form" onsubmit={(e) => void go(e)}>
            <h1>{chosen.title}</h1>
            {#if testing}<p class="test">{t('start.testNotice')}</p>{/if}
            <p class="meta">
                {chosen.customer ?? ''}{chosen.customer ? ' · ' : ''}{t('start.version', {
                    version: (testing ? chosen.candidateVersion : chosen.currentVersion) ?? 0,
                })}
                · {t('start.items', { count: testing ? chosen.candidateItemCount : chosen.itemCount })}
            </p>
            <!-- typed, typed by a hand scanner (its closing Enter moves on to the name) or read from the delivery note's
                 barcode with the camera -->
            <ScanInput
                id="start-reference"
                label={t('start.reference')}
                hint={rules.length > 0
                    ? t('start.referenceRules', { rules: rules.join(', ') })
                    : t('start.referenceHint')}
                bind:value={reference}
                required
                autocomplete="off"
                onscan={(code) => (reference = code.trim())}
            />
            <TextField
                label={t('start.performedBy')}
                hint={person ? t('start.performedBySignedIn') : t('start.performedByHint')}
                bind:value={performedBy}
                required
                autocomplete="name"
            />
            {#if wrong}<p class="error" role="alert">{wrong}</p>
            {:else if starting.code}
                <!-- no value lists yet: the server's ValueLists.NotFound, in the app's words -->
                <p class="error" role="alert">
                    {starting.code === 'ValueLists.NotFound' ? t('start.noLists') : t(starting.code)}
                </p>
            {/if}
            <div class="buttons">
                <Button type="submit" loading={starting.pending} disabled={!reference.trim() || !performedBy.trim()}>
                    {t(testing ? 'start.goTest' : 'start.go')}
                </Button>
                <Button variant="ghost" onclick={() => (chosen = null)}>{t('start.cancel')}</Button>
            </div>
        </form>
    {:else}
        <h1>{t('start.title')}</h1>
        {#if open.items.length > 0}
            <h2>{t('start.openIntro')}</h2>
            <ul class="rows">
                {#each open.items as run (run.id)}
                    <li>
                        <a class="card row" href={`#/runs/${run.id}/fill`}>
                            <span class="title">
                                {#if run.test}<span class="test">{t('run.test')}</span>{/if}
                                {run.reference} · {run.title}
                            </span>
                            <span class="meta">
                                {run.performedBy} · {t('start.answered', { count: run.answerCount })}
                            </span>
                            <span class="go">{t('start.open')} ›</span>
                        </a>
                    </li>
                {/each}
            </ul>
            <h2>{t('start.intro')}</h2>
        {:else}
            <p class="meta">{t('start.intro')}</p>
        {/if}
        <TextField label={t('start.filter')} hint={t('start.filterHint')} bind:value={filter} type="search" />
        {#if !checklists.ready}
            <p><Spinner /> {t('app.loading')}</p>
        {:else if shown.length === 0}
            <p>{t('start.none')}</p>
        {:else}
            <ul class="rows">
                {#each shown as row (row.id)}
                    <li>
                        <button
                            type="button"
                            class="card row"
                            onclick={() => {
                                choose(row);
                            }}
                        >
                            <span class="title">{row.title}</span>
                            <span class="meta">
                                {row.customer ?? ''}{row.customer ? ' · ' : ''}{t('start.version', {
                                    version: row.currentVersion,
                                })}
                                · {t('start.items', { count: row.itemCount })}
                            </span>
                        </button>
                    </li>
                {/each}
            </ul>
        {/if}
        {#if shownInTest.length > 0}
            <h2>{t('start.inTest')}</h2>
            <p class="meta">{t('start.inTestIntro')}</p>
            <ul class="rows" aria-label={t('start.inTest')}>
                {#each shownInTest as row (row.id)}
                    <li>
                        <button
                            type="button"
                            class="card row"
                            onclick={() => {
                                choose(row, true);
                            }}
                        >
                            <span class="title"><span class="test">{t('run.test')}</span> {row.title}</span>
                            <span class="meta">
                                {row.customer ?? ''}{row.customer ? ' · ' : ''}{t('start.version', {
                                    version: row.candidateVersion ?? 0,
                                })}
                                · {t('start.items', { count: row.candidateItemCount })}
                            </span>
                        </button>
                    </li>
                {/each}
            </ul>
        {/if}
    {/if}
</section>

<style>
    .start {
        max-width: 42rem;
        margin: 0 auto;
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
    }
    h2 {
        font-size: 1rem;
        margin: 0.5rem 0 0;
    }
    .rows {
        list-style: none;
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
    }
    .card {
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
    }
    .row {
        display: flex;
        flex-direction: column;
        align-items: flex-start;
        gap: 0.2rem;
        width: 100%;
        min-height: 56px;
        padding: 0.75rem 1rem;
        text-align: left;
        font: inherit;
        color: inherit;
        text-decoration: none;
        cursor: pointer;
    }
    .row:hover,
    .row:focus-visible {
        border-color: var(--t-color-accent);
    }
    .test {
        background: var(--wb-test);
        color: var(--wb-test-fg);
        border-radius: 4px;
        padding: 0.1rem 0.4rem;
        font-weight: 700;
    }
    .title {
        font-weight: 600;
    }
    .meta {
        color: var(--t-color-fg-muted);
        margin: 0;
    }
    .go {
        color: var(--t-color-accent);
        font-weight: 600;
    }
    .form {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        padding: 1rem;
    }
    .buttons {
        display: flex;
        gap: 0.5rem;
    }
    .error {
        color: var(--t-color-danger);
        margin: 0;
    }
</style>
