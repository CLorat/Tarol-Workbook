<!--
  @component
  A checklist as a worker will see it, read-only. Without `answers` (the editor's preview) everything is shown: sections,
  questions with their kind, range and expected answer, notes, and what shows only for some answers ("If no", "If Seal
  intact is no") or once per instance ("For each pallet"), indented. With `answers` (a run), the questions that showed, a
  heading per instance, each answer and a deviation's note.
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import type { Answer, PhotoOf } from './api';
    import PhotoThumbs from './PhotoThumbs.svelte';
    import {
        allItems,
        answered,
        expected,
        measureText,
        offered,
        photosByKey,
        rows,
        showingIn,
        shown,
        type Condition,
        type Definition,
        type Given,
        type Item,
        textRules,
    } from './checklist';

    const {
        definition,
        answers,
        photos = [],
    }: {
        definition: Definition;
        answers?: readonly Answer[] | undefined;
        /** A run's photos (Run.photos). */
        photos?: readonly PhotoOf[];
    } = $props();
    const photosOf = $derived(photosByKey(photos));
    const t = getMessages();
    const given = $derived(
        new Map<string, Given>((answers ?? []).map((a) => [a.item, { value: a.value, note: a.note }])),
    );
    const byKey = $derived(new Map((answers ?? []).map((a) => [a.item, a])));
    const labels = $derived(new Map(allItems(definition).map((i) => [i.key, i.label])));

    // "If no", "If Seal intact is not 1 to 2", "If deviation"
    function condition(when: Condition): string {
        const values = when.deviation
            ? t('preview.deviation')
            : when.min !== undefined || when.max !== undefined
              ? when.min === when.max
                  ? String(when.min)
                  : (expected({ kind: 'Number', min: when.min, max: when.max } as Item) ?? '')
              : when.values.join(' / ');
        const answer = when.not ? t('preview.not', { values }) : values;
        return when.of === undefined
            ? t('preview.when', { values: answer })
            : t('preview.whenOther', { question: labels.get(when.of) ?? when.of, values: answer });
    }

    function repeat(item: Item): string {
        const spec = item.repeat;
        if (!spec) return item.label;
        return spec.source === 'Rows' || spec.of === undefined
            ? t('preview.repeatRows', { noun: spec.noun })
            : t('preview.repeat', { noun: spec.noun, question: labels.get(spec.of) ?? spec.of });
    }
</script>

{#snippet itemRow(item: Item)}
    {@const range = expected(item)}
    {@const rules = textRules(item)}
    <li>
        {#if item.when}<span class="when">{condition(item.when)}</span>{/if}
        {#if item.kind === 'Group'}
            <ul>
                {#each item.children as child (child.key)}{@render itemRow(child)}{/each}
            </ul>
        {:else if item.kind === 'Repeat'}
            <span class="when">{repeat(item)}</span>
            <ul>
                {#each item.children as child (child.key)}{@render itemRow(child)}{/each}
            </ul>
        {:else}
            <div class="line">
                <span class="label">{item.label}</span>
                <span class="kind">
                    {t(`kind.${item.kind}`)}{item.unit ? ` (${item.unit})` : ''}{item.options.length > 0
                        ? `: ${offered(item).join(' / ')}`
                        : ''}{item.optional ? ` · ${t('run.optional')}` : ''}
                </span>
            </div>
            {#if range}<span class="hint">{t('run.expected', { range })}</span>{/if}
            {#if rules.length > 0}<span class="hint">{t('run.rules', { rules: rules.join(', ') })}</span>{/if}
            {#if item.updates}
                <span class="hint">{t('preview.updates', { field: item.updates })}</span>
            {/if}
            {#if item.hint}<span class="hint">{item.hint}</span>{/if}
            {#if item.children.length > 0}
                <ul>
                    {#each item.children as child (child.key)}{@render itemRow(child)}{/each}
                </ul>
            {/if}
        {/if}
    </li>
{/snippet}

{#if definition.sections.length === 0}
    <p class="hint">{t('preview.empty')}</p>
{:else if answers}
    <div class="view">
        {#each definition.sections as section, index (index)}
            {@const asked = showingIn(definition, section, given)}
            {#if asked.length > 0}
                <section>
                    {#if section.title}<h3>{section.title}</h3>{/if}
                    {#if section.text}<p class="hint">{section.text}</p>{/if}
                    <ul class="flat">
                        {#each rows(asked) as row (row.id)}
                            {#if row.kind === 'heading'}
                                <li class="instance" style:--depth={row.depth}>{row.instance.label}</li>
                            {:else if answered(row.asked.item)}
                                {@const answer = byKey.get(row.asked.key)}
                                {@const item = row.asked.item}
                                <li class:deviation={answer?.deviation} style:--depth={row.asked.depth}>
                                    <div class="line">
                                        <span class="label">
                                            {item.kind === 'Repeat'
                                                ? t('run.rows', {
                                                      noun: item.repeat?.noun ?? '',
                                                      count: answer?.value ?? '0',
                                                  })
                                                : item.label}
                                        </span>
                                        {#if item.kind === 'Photo'}
                                            <span class="answer">
                                                {t('preview.photoCount', {
                                                    count: photosOf.get(row.asked.key)?.length ?? 0,
                                                })}
                                            </span>
                                        {:else if item.kind !== 'Repeat'}
                                            <span class="answer">{answer ? shown(item, answer.value) : '—'}</span>
                                        {/if}
                                    </div>
                                    {#if item.kind === 'Photo'}
                                        <PhotoThumbs photos={photosOf.get(row.asked.key) ?? []} label={item.label} />
                                    {/if}
                                    {#if answer?.note}<span class="note">{answer.note}</span>{/if}
                                </li>
                            {/if}
                        {/each}
                    </ul>
                </section>
            {/if}
        {/each}
    </div>
{:else}
    <div class="view">
        {#if definition.asset}
            {@const { type, show } = definition.asset}
            <p class="hint">
                {show ? t('preview.assetFields', { type, fields: show.join(', ') }) : t('preview.asset', { type })}
            </p>
        {/if}
        {#if definition.summary}
            <section>
                <h3>{t('summary.title')}</h3>
                <ul>
                    {#each definition.summary as line (line.line)}
                        <li>
                            <div class="line">
                                <span class="label">{line.label}</span>
                                <span class="kind">{measureText(definition, line)}</span>
                            </div>
                        </li>
                    {/each}
                </ul>
            </section>
        {/if}
        {#each definition.sections as section, index (index)}
            <section>
                {#if section.when}<span class="when">{condition(section.when)}</span>{/if}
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
        border-left: 2px dashed var(--t-color-border);
    }
    li {
        display: flex;
        flex-direction: column;
        gap: 0.1rem;
    }
    ul.flat > li {
        margin-left: calc(var(--depth, 0) * 0.75rem);
    }
    .instance {
        font-weight: 600;
        margin-top: 0.25rem;
    }
    li.deviation > .line .answer {
        color: var(--t-color-danger);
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
        color: var(--t-color-fg-muted);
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
        background: var(--wb-warning-tint);
        padding: 0.15rem 0.4rem;
        border-radius: 4px;
    }
    p {
        margin: 0;
    }
</style>
