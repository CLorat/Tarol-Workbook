<!--
  @component
  A run's audit trail (decision W-19), as the PDF with changes prints it: every step in order with when, who and what, the
  question it concerns (with its instance: "Label · pallet 3"), the value given or the reason a saved answer was withdrawn or
  a photo removed. Who is the person's name where the host knows it (W-47), else the id. Who and when read "not recorded" only for steps stored before they were.
-->
<script lang="ts">
    import { getScreenContext } from '@clorat/tarol-components';
    import { getMessages } from '@clorat/tarol-design';
    import type { TrailEntry } from './api';
    import { allItems, shown, type Definition } from './checklist';

    const { definition, trail }: { definition: Definition; trail: readonly TrailEntry[] } = $props();
    const t = getMessages();
    const screens = getScreenContext();
    $effect(() => {
        screens.wantUsers?.(trail.flatMap((e) => (e.by === null ? [] : [e.by])));
    });
    const who = (id: string): string => screens.format?.user?.(id) ?? id;
    const items = $derived(new Map(allItems(definition).map((i) => [i.key, i])));
    const time = new Intl.DateTimeFormat(undefined, { dateStyle: 'short', timeStyle: 'medium' });

    // the question at an answer key, with the instances it is in
    function question(key: string): string {
        const parts = key.split('.');
        const label = items.get(parts[parts.length - 1] ?? '')?.label ?? key;
        const instances: string[] = [];
        for (let i = 0; i + 1 < parts.length; i += 2) {
            const repeat = parts[i] ?? '';
            instances.push(`${items.get(repeat)?.repeat?.noun ?? repeat} ${parts[i + 1] ?? ''}`);
        }
        return [label, ...instances].join(' · ');
    }

    function detail(entry: TrailEntry): string {
        if (entry.reason !== null) return t('trail.reason', { reason: entry.reason });
        if (entry.value === null) return '';
        const item = items.get(entry.item?.split('.').at(-1) ?? '');
        const value = item ? shown(item, entry.value) : entry.value;
        return entry.note ? `${value} (${entry.note})` : value;
    }
</script>

<section class="trail" aria-labelledby="trail-title">
    <h2 id="trail-title">{t('trail.title')}</h2>
    <ol>
        {#each trail as entry, index (index)}
            <li class:withdrawn={entry.action === 'Withdrawn' || entry.action === 'PhotoRemoved'}>
                <span class="when">
                    {entry.at ? time.format(new Date(entry.at)) : t('trail.notRecorded')} · {entry.by === null
                        ? t('trail.notRecorded')
                        : who(entry.by)}
                </span>
                <span class="what">
                    {t(`enum.TrailAction.${entry.action}`)}{entry.item ? `: ${question(entry.item)}` : ''}
                </span>
                {#if detail(entry)}<span class="detail">{detail(entry)}</span>{/if}
            </li>
        {/each}
    </ol>
</section>

<style>
    .trail {
        margin-top: 1.25rem;
    }
    h2 {
        font-size: 1.05rem;
        margin: 0 0 0.5rem;
    }
    ol {
        list-style: none;
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: 0.35rem;
    }
    li {
        display: flex;
        flex-direction: column;
        border-left: 3px solid var(--t-color-border);
        padding: 0.15rem 0 0.15rem 0.6rem;
    }
    li.withdrawn {
        border-left-color: var(--t-color-warning);
    }
    .when {
        font-size: 0.8rem;
        color: var(--t-color-fg-muted);
    }
    .detail {
        font-size: 0.9rem;
    }
</style>
