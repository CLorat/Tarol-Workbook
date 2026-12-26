<!--
  @component
  What a run's checklist calculates (its `Summary:`, W-44), as the server says it and the PDF prints it: a line per value,
  and for a time in a For each one value per instance. Shown before completing and above a closed run's answers.
-->
<script lang="ts">
    import { Button, getMessages, Spinner } from '@clorat/tarol-design';
    import { query } from '@clorat/tarol-svelte';
    import { requests, type RunId, type RunSummary } from './api';

    const { run }: { run: RunId } = $props();
    const t = getMessages();
    const summary = query<RunSummary>(() => requests.summarizeRun({ run }));
</script>

<section class="summary" aria-labelledby="summary-title">
    <h2 id="summary-title">{t('summary.title')}</h2>
    {#if summary.violation}
        <p role="alert">{t('summary.failed')}</p>
        <Button onclick={() => void summary.refresh()}>{t('summary.retry')}</Button>
    {:else if summary.value}
        <dl>
            {#each summary.value.lines as line, index (index)}
                <div class="line">
                    <dt>{line.label}</dt>
                    <dd>
                        {#if line.value !== null}<strong>{line.value}</strong>{/if}
                        {#if line.detail}<span class="detail">{line.detail}</span>{/if}
                        {#each line.parts as part, number (number)}
                            <span class="part">
                                {part.where}: <strong>{part.value}</strong>
                                {#if part.detail}<span class="detail">{part.detail}</span>{/if}
                            </span>
                        {/each}
                    </dd>
                </div>
            {/each}
        </dl>
    {:else}
        <p><Spinner /> {t('app.loading')}</p>
    {/if}
</section>

<style>
    .summary {
        padding: 0.75rem 1rem;
        margin-bottom: 0.75rem;
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
    }
    h2 {
        font-size: 1.05rem;
        margin: 0 0 0.25rem;
    }
    dl,
    dd,
    p {
        margin: 0;
    }
    .line {
        display: flex;
        justify-content: space-between;
        gap: 1rem;
        padding: 0.4rem 0;
    }
    .line + .line {
        border-top: 1px solid var(--t-color-border);
    }
    dd {
        display: flex;
        flex-direction: column;
        text-align: right;
    }
    .detail {
        font-size: 0.85rem;
        color: var(--t-color-fg-muted);
    }
</style>
