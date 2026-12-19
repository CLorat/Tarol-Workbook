<!--
  @component
  A checklist being filled in, made for a phone: the sections and their items one below the other, each answer saved as it
  is given (the server keeps it, so a closed browser loses nothing), what is still open at the bottom, and Complete once
  nothing is. A completed run shows its answers and the PDF.
-->
<script lang="ts">
    import { Button, getMessages, Spinner } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type RunDetails, type RunId } from './api';
    import ChecklistView from './ChecklistView.svelte';
    import ItemTree from './ItemTree.svelte';
    import { open, parseDefinition, showing, type Given, type Item } from './checklist';

    const { id }: { id: string } = $props();
    const t = getMessages();

    const run = query<RunDetails>(() => requests.runDetails({ run: id as RunId }));
    const answer = action(requests.answerItem);
    const clear = action(requests.clearAnswer);
    const complete = action(requests.completeRun);

    const definition = $derived(run.value ? parseDefinition(run.value.definition) : { sections: [] });
    const answers = $derived(
        new Map<string, Given>((run.value?.answers ?? []).map((a) => [a.item, { value: a.value, note: a.note }])),
    );
    const visible = $derived(showing(definition, answers));
    const answeredCount = $derived(visible.filter((i) => answers.has(i.key)).length);
    const remaining = $derived(open(definition, answers));
    const ready = $derived(remaining.missing.length === 0 && remaining.unexplained.length === 0);
    const closed = $derived(run.value !== undefined && run.value.state !== 'InProgress');
    const pdf = $derived(`/api/runs/${encodeURIComponent(id)}/pdf`);

    let pending = $state<string | null>(null);
    let errors = $state<Record<string, string>>({});

    async function save(item: Item, value: string, note: string | null): Promise<void> {
        pending = item.key;
        const result = await answer.run({ run: id as RunId, item: item.key, value, note });
        pending = null;
        const others = Object.fromEntries(Object.entries(errors).filter(([key]) => key !== item.key));
        errors = result && !result.ok ? { ...others, [item.key]: t(answer.code ?? 'Unexpected') } : others;
    }

    async function remove(item: Item): Promise<void> {
        pending = item.key;
        await clear.run({ run: id as RunId, item: item.key });
        pending = null;
    }

    async function finish(): Promise<void> {
        const result = await complete.run({ run: id as RunId });
        if (result?.ok) scrollTo({ top: 0 });
    }

    function goTo(item: Item): void {
        const element = document.getElementById(`item-${item.key}`);
        element?.scrollIntoView({ behavior: 'smooth', block: 'center' });
        element?.querySelector<HTMLElement>('button, input, textarea')?.focus({ preventScroll: true });
    }

    // the progress counts the items that show (a condition can add some)
    const total = $derived(visible.length);
</script>

{#if run.value}
    {@const r = run.value}
    <section class="runner">
        <header class="head">
            <h1>{r.title}</h1>
            <p class="meta">
                <strong>{r.reference}</strong> · {r.performedBy}{r.customer ? ` · ${r.customer}` : ''}
            </p>
            {#if !closed}
                <div
                    class="progress"
                    role="progressbar"
                    aria-label={t('run.progressLabel')}
                    aria-valuemin={0}
                    aria-valuemax={total}
                    aria-valuenow={answeredCount}
                >
                    <div class="bar" style:width={`${total === 0 ? 0 : (answeredCount / total) * 100}%`}></div>
                </div>
                <p class="meta">{t('run.progress', { answered: answeredCount, total })}</p>
            {/if}
        </header>

        {#if r.state === 'Completed'}
            <div class="banner done" role="status">
                <p>{t('run.completed')}</p>
                <div class="actions">
                    <a class="button primary" href={pdf} download>{t('run.pdf')}</a>
                    <a class="button" href="#/start">{t('run.another')}</a>
                </div>
            </div>
        {:else if r.state === 'Cancelled'}
            <div class="banner cancelled" role="status"><p>{t('run.cancelled')} {r.cancelReason ?? ''}</p></div>
        {/if}

        {#if closed}
            <ChecklistView {definition} answers={r.answers} />
        {:else}
            {#each definition.sections as section, index (index)}
                <section class="section">
                    {#if section.title}<h2>{section.title}</h2>{/if}
                    {#if section.text}<p class="intro">{section.text}</p>{/if}
                    <ul class="items">
                        {#each section.items as item (item.key)}
                            <ItemTree
                                {item}
                                {answers}
                                disabled={pending !== null}
                                {pending}
                                {errors}
                                onanswer={(i: Item, value: string, note: string | null) => void save(i, value, note)}
                                onclear={(i: Item) => void remove(i)}
                            />
                        {/each}
                    </ul>
                </section>
            {/each}
        {/if}

        {#if !closed}
            <footer class="finish">
                {#if remaining.missing.length > 0}
                    <p>
                        {t('run.missing', { count: remaining.missing.length })}
                        <button
                            type="button"
                            class="link"
                            onclick={() => {
                                const first = remaining.missing[0];
                                if (first) goTo(first);
                            }}
                        >
                            {t('run.goTo')}
                        </button>
                    </p>
                {/if}
                {#if remaining.unexplained.length > 0}
                    <p>
                        {t('run.unexplained', { count: remaining.unexplained.length })}
                        <button
                            type="button"
                            class="link"
                            onclick={() => {
                                const first = remaining.unexplained[0];
                                if (first) goTo(first);
                            }}
                        >
                            {t('run.goTo')}
                        </button>
                    </p>
                {/if}
                {#if complete.code}<p class="error" role="alert">{t(complete.code)}</p>{/if}
                <Button variant="primary" disabled={!ready} loading={complete.pending} onclick={() => void finish()}>
                    {t('run.complete')}
                </Button>
            </footer>
        {/if}
    </section>
{:else if run.violation}
    <p role="alert">{t(run.violation.kind === 'error' ? run.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .runner {
        max-width: 42rem;
        margin: 0 auto;
        display: flex;
        flex-direction: column;
        gap: 1rem;
        padding-bottom: 2rem;
    }
    .head {
        position: sticky;
        top: 0;
        z-index: 1;
        background: var(--t-color-bg, #fff);
        padding: 0.25rem 0 0.5rem;
        border-bottom: 1px solid var(--t-color-border, #d0d4da);
    }
    h1 {
        font-size: 1.3rem;
        margin: 0 0 0.25rem;
    }
    h2 {
        font-size: 1.15rem;
        margin: 0.5rem 0;
    }
    .meta,
    .intro {
        margin: 0.25rem 0;
        color: var(--t-color-text-muted, #5f6368);
    }
    .progress {
        height: 6px;
        background: #e3e6ea;
        border-radius: 3px;
        overflow: hidden;
        margin-top: 0.5rem;
    }
    .bar {
        height: 100%;
        background: #2e7d32;
        transition: width 0.2s;
    }
    .items {
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: 0.6rem;
    }
    .banner {
        border-radius: 8px;
        padding: 0.75rem 1rem;
    }
    .banner p {
        margin: 0 0 0.5rem;
        font-weight: 600;
    }
    .done {
        background: #e8f5e9;
        border: 1px solid #2e7d32;
    }
    .cancelled {
        background: #f5f5f5;
        border: 1px solid #9e9e9e;
    }
    .actions {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
    }
    .button {
        display: inline-flex;
        align-items: center;
        min-height: 44px;
        padding: 0 1rem;
        border-radius: 8px;
        border: 2px solid var(--t-color-accent, #b4500a);
        color: var(--t-color-accent, #b4500a);
        text-decoration: none;
        font-weight: 600;
    }
    .button.primary {
        background: var(--t-color-accent, #b4500a);
        color: #fff;
    }
    .finish {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        padding: 1rem;
        border: 1px solid var(--t-color-border, #d0d4da);
        border-radius: 8px;
        background: #fafafa;
    }
    .finish p {
        margin: 0;
    }
    .error {
        color: #b71c1c;
    }
    .link {
        background: none;
        border: 0;
        padding: 0 0.25rem;
        color: var(--t-color-accent, #b4500a);
        text-decoration: underline;
        font: inherit;
        cursor: pointer;
    }
</style>
