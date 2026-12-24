<!--
  @component
  The admin's value lists (W-27): one text, `# Carriers` starts a list and every line after it is a value. Mistakes show while
  typing, with their line; the server refuses the same ones. A run copies the values it needs when it starts, so a change
  reaches the runs started after it.
-->
<script lang="ts">
    import { Button, getMessages, getToasts, Spinner } from '@clorat/tarol-design';
    import { action, list, query } from '@clorat/tarol-svelte';
    import { requests, type ValueListsId, type ValueListsIndexRow, type ValueListsView } from './api';
    import { readLists } from './checklist';

    const t = getMessages();
    const toasts = getToasts();
    const index = list<ValueListsIndexRow>(() => requests.valueListsIndex({ limit: 1 }));
    const id = $derived(index.items[0]?.id as ValueListsId | undefined);
    const view = query<ValueListsView>(() => (id ? requests.valueListsView({ valueLists: id }) : null));
    const create = action(requests.createValueLists);
    const save = action(requests.saveValueLists);

    let source = $state<string | null>(null);
    // the saved text until the admin types
    const text = $derived(source ?? view.value?.source ?? '');
    const read = $derived(readLists(text));
    const changed = $derived(source !== null && source !== (view.value?.source ?? ''));

    async function store(): Promise<void> {
        if (read.mistake) return;
        const result = id ? await save.run({ valueLists: id, source: text }) : await create.run({ source: text });
        if (result?.ok) {
            toasts.show(t('lists.saved'), { kind: 'success' });
            source = null;
            await Promise.all([index.refresh(), view.refresh()]);
        }
    }
</script>

<section class="lists">
    <h1>{t('lists.title')}</h1>
    <p class="meta">{t('lists.intro')}</p>
    {#if !index.ready || (id && !view.value)}
        <p><Spinner /> {t('app.loading')}</p>
    {:else}
        <label for="value-lists">{t('lists.label')}</label>
        <textarea
            id="value-lists"
            rows="18"
            spellcheck="false"
            value={text}
            oninput={(e) => (source = e.currentTarget.value)}></textarea>
        {#if read.mistake}
            <p class="error" role="alert">{read.mistake}</p>
        {:else}
            <p class="meta">
                {read.lists.map((l) => t('lists.count', { name: l.name, count: l.values.length })).join(' · ')}
            </p>
        {/if}
        {@const refused = save.code ?? create.code}
        {#if refused}<p class="error" role="alert">{t(refused)}</p>{/if}
        <Button
            loading={save.pending || create.pending}
            disabled={read.mistake !== null || (id !== undefined && !changed)}
            onclick={() => void store()}
        >
            {id ? t('lists.save') : t('lists.create')}
        </Button>
    {/if}
</section>

<style>
    .lists {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 48rem;
    }
    textarea {
        font-family: ui-monospace, monospace;
        font-size: 14px;
        padding: 0.5rem;
        border-radius: 6px;
        border: 1px solid #c9ccd3;
    }
    .meta {
        color: #555;
    }
    .error {
        color: #b3261e;
    }
</style>
