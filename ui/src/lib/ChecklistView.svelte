<!--
  @component
  A checklist as a worker will see it, read-only: sections, items with their kind, range and expected answers, hints, and
  the items a condition shows, indented. With `answers` (a run), each item shows its answer and a deviation its note; the
  items a condition hid are left out.
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import type { Answer } from './api';
    import { expected, shown, shows, type Definition, type Given, type Item } from './checklist';

    const { definition, answers }: { definition: Definition; answers?: readonly Answer[] | undefined } = $props();
    const t = getMessages();
    const given = $derived(
        new Map<string, Given>((answers ?? []).map((a) => [a.item, { value: a.value, note: a.note }])),
    );
    const byKey = $derived(new Map((answers ?? []).map((a) => [a.item, a])));

    function visibleChildren(item: Item): Item[] {
        return answers ? item.children.filter((c) => shows(item, c, given)) : item.children;
    }

    function condition(item: Item): string | null {
        if (!item.when) return null;
        if (item.when.deviation) return t('preview.whenDeviation');
        return t('preview.when', { values: item.when.values.join(' / ') });
    }
</script>

{#snippet itemRow(item: Item)}
    {@const answer = byKey.get(item.key)}
    {@const range = expected(item)}
    {@const children = visibleChildren(item)}
    <li class:deviation={answer?.deviation}>
        {#if condition(item)}<span class="when">{condition(item)}</span>{/if}
        <div class="line">
            <span class="label">{item.label}</span>
            {#if answers}
                <span class="answer">{answer ? shown(item, answer.value) : '—'}</span>
            {:else}
                <span class="kind">
                    {t(`kind.${item.kind}`)}{item.unit ? ` (${item.unit})` : ''}{item.options.length > 0
                        ? `: ${item.options.join(' / ')}`
                        : ''}{item.optional ? ` · ${t('run.optional')}` : ''}
                </span>
            {/if}
        </div>
        {#if range && !answers}<span class="hint">{t('run.expected', { range })}</span>{/if}
        {#if item.hint && !answers}<span class="hint">{item.hint}</span>{/if}
        {#if answer?.note}<span class="note">{answer.note}</span>{/if}
        {#if children.length > 0}
            <ul>
                {#each children as child (child.key)}{@render itemRow(child)}{/each}
            </ul>
        {/if}
    </li>
{/snippet}

{#if definition.sections.length === 0}
    <p class="hint">{t('preview.empty')}</p>
{:else}
    <div class="view">
        {#each definition.sections as section, index (index)}
            <section>
                {#if section.title}<h3>{section.title}</h3>{/if}
                {#if section.text}<p class="hint">{section.text}</p>{/if}
                <ul>
                    {#each section.items as item (item.key)}{@render itemRow(item)}{/each}
                </ul>
            </section>
        {/each}
    </div>
{/if}

<style>
    .view {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
    }
    h3 {
        font-size: 1rem;
        margin: 0 0 0.25rem;
    }
    ul {
        list-style: none;
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: 0.35rem;
    }
    ul ul {
        margin: 0.35rem 0 0 0.5rem;
        padding-left: 0.75rem;
        border-left: 2px dashed var(--t-color-border, #c4c9d0);
    }
    li {
        display: flex;
        flex-direction: column;
        gap: 0.1rem;
    }
    li.deviation > .line .answer {
        color: #b71c1c;
        font-weight: 600;
    }
    .line {
        display: flex;
        justify-content: space-between;
        gap: 1rem;
    }
    .kind,
    .hint,
    .when {
        color: var(--t-color-text-muted, #5f6368);
        font-size: 0.9em;
    }
    .when {
        font-style: italic;
    }
    .answer {
        text-align: right;
        font-weight: 500;
    }
    .note {
        font-style: italic;
        background: #fff3e0;
        padding: 0.15rem 0.4rem;
        border-radius: 4px;
    }
    p {
        margin: 0;
    }
</style>
