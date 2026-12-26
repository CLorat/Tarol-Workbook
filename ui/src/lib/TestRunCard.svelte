<!--
  @component
  One completed test run for the person who releases (W-45): who tested what and when, its deviations, the summary the checklist
  calculates and every answer, open from the start, as they are what the release is decided on.
-->
<script lang="ts">
    import { getMessages, Spinner } from '@clorat/tarol-design';
    import { query } from '@clorat/tarol-svelte';
    import { requests, type RunDetails, type TestRun } from './api';
    import { parseDefinition } from './checklist';
    import ChecklistView from './ChecklistView.svelte';
    import RunPdfLink from './RunPdfLink.svelte';
    import RunSummary from './RunSummary.svelte';

    const { run }: { run: TestRun } = $props();
    const t = getMessages();
    const id = $derived(run.run);
    const details = query<RunDetails>(() => requests.runDetails({ run: id }));
    const definition = $derived(details.value ? parseDefinition(details.value.definition) : undefined);
    const when = $derived(
        new Date(run.completedAt).toLocaleString('en-CA', { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23' }),
    );
</script>

<article class="test-run">
    <header>
        <h2>{run.reference}</h2>
        <p class="meta">
            {t('release.by', { name: run.performedBy, when })} ·
            <span class:deviates={run.deviations > 0}>{t('release.deviations', { count: run.deviations })}</span>
        </p>
        <RunPdfLink class="link" run={id} trail label={t('detail.pdfChanges')} />
    </header>
    {#if details.value && definition}
        {#if definition.summary}<RunSummary run={id} />{/if}
        <details open>
            <summary>{t('detail.answers')}</summary>
            <ChecklistView {definition} answers={details.value.answers} photos={details.value.photos} />
        </details>
    {:else if details.violation}
        <p role="alert">{t(details.violation.kind === 'error' ? details.violation.code : 'Unexpected')}</p>
    {:else}
        <p><Spinner /> {t('app.loading')}</p>
    {/if}
</article>

<style>
    .test-run {
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
        padding: 0.75rem 1rem;
    }
    header {
        margin-bottom: 0.75rem;
    }
    h2 {
        font-size: 1.05rem;
        margin: 0;
    }
    p {
        margin: 0.25rem 0;
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
    .deviates {
        color: var(--t-color-danger);
        font-weight: 600;
    }
    summary {
        cursor: pointer;
        font-weight: 600;
        margin-bottom: 0.5rem;
    }
</style>
