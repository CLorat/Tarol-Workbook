<!--
  @component
  Values of the asset with their labels: what was known when a run started (W-50), above the questions while the worker checks, and
  what the completed checklist changed (W-51). Both are the run's own copy, so they read the same however the asset changes.
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import { knownText, type KnownValue } from './checklist';

    const { title, values }: { title: string; values: readonly KnownValue[] } = $props();
    const id = $props.id();
    const t = getMessages();
    const words = $derived({ yes: t('run.yes'), no: t('run.no'), empty: t('assets.empty') });
</script>

<section class="known" aria-labelledby={id}>
    <h2 {id}>{title}</h2>
    {#if values.length > 0}
        <dl>
            {#each values as value (value.label)}
                <div class="line">
                    <dt>{value.label}</dt>
                    <dd class:empty={value.value === undefined}>{knownText(value, words)}</dd>
                </div>
            {/each}
        </dl>
    {:else}
        <p>{t('run.knownNothing')}</p>
    {/if}
</section>

<style>
    .known {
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
    dt {
        flex-shrink: 0;
        max-width: 50%;
    }
    dd {
        min-width: 0;
        overflow-wrap: anywhere;
        white-space: pre-line;
        text-align: right;
        font-weight: 600;
    }
    .empty,
    p {
        color: var(--t-color-fg-muted);
        font-weight: 400;
    }
</style>
