<!--
  @component
  The assets the warehouse checks again and again (W-49): one type at a time, with a column for each of its fields, found by
  number or by anything filled in. An admin adds an asset and reaches the types from here; a worker looks.
-->
<script lang="ts" module>
    // the type looked at last, so the way back from an asset leads to its own table
    let last: string | null = null;
</script>

<script lang="ts">
    import { Button, Dialog, getMessages, Select, Spinner, TextField } from '@clorat/tarol-design';
    import { action, list } from '@clorat/tarol-svelte';
    import { requests, type AssetsRow, type AssetState, type AssetTypeId, type AssetTypesRow } from './api';
    import { toDos, written } from './assets';

    const { admin, locale }: { admin: boolean; locale: string } = $props();
    const t = getMessages();

    const types = list<AssetTypesRow>(() => requests.assetTypes({ state: 'Active', limit: 200 }));
    let chosen = $state<string | null>(last);
    const type = $derived(types.items.find((x) => x.id === chosen) ?? types.items[0]);
    let status = $state<AssetState>('InUse');
    const assets = list<AssetsRow>(() => (type ? requests.assets({ type: type.id, state: status, limit: 200 }) : null));

    let filter = $state('');
    const fields = $derived((type?.fields ?? []).filter((f) => !f.retired));
    const words = $derived({ yes: t('run.yes'), no: t('run.no') });
    const rows = $derived(
        assets.items.map((asset) => ({
            asset,
            cells: fields.map((f) => {
                const value = asset.values.find((v) => v.field === f.key);
                return value ? written(f, value, words, locale) : '';
            }),
            open: toDos(fields, asset.values).length,
        })),
    );
    const shown = $derived.by(() => {
        const wanted = filter.trim().toLowerCase().split(/\s+/).filter(Boolean);
        return rows.filter((r) => {
            const text = [r.asset.number, ...r.cells].join(' ').toLowerCase();
            return wanted.every((w) => text.includes(w));
        });
    });

    const add = action(requests.addAsset);
    let adding = $state(false);
    let number = $state('');

    async function create(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        if (!type) return;
        const result = await add.run({ type: type.id as AssetTypeId, number: number.trim() });
        if (result?.ok) location.hash = `#/assets/${result.value.id}`;
    }
</script>

<section class="assets">
    <header>
        <h1>{t('assets.title')}</h1>
        {#if admin}
            <a href="#/asset-types">{t('assets.types')}</a>
            {#if type}
                <Button
                    onclick={() => {
                        number = '';
                        add.reset();
                        adding = true;
                    }}
                >
                    {t('command.AddAsset')}
                </Button>
            {/if}
        {/if}
    </header>
    {#if types.violation}
        <p role="alert">{t(types.violation.kind === 'error' ? types.violation.code : 'Unexpected')}</p>
    {:else if !types.ready}
        <p><Spinner /> {t('app.loading')}</p>
    {:else if !type}
        <p>{t(admin ? 'assets.noTypes' : 'assets.noTypesWorker')}</p>
    {:else}
        <div class="filters">
            <Select
                label={t('field.Asset.type')}
                options={types.items.map((x) => ({ value: x.id, label: x.name }))}
                bind:value={() => type.id, (v) => (chosen = last = v)}
            />
            <TextField label={t('assets.filter')} hint={t('assets.filterHint')} type="search" bind:value={filter} />
            <Select
                label={t('assets.show')}
                options={[
                    { value: 'InUse', label: t('state.Asset.InUse') },
                    { value: 'Retired', label: t('state.Asset.Retired') },
                ]}
                bind:value={() => status, (v) => (status = v)}
            />
        </div>
        {#if !assets.ready}
            <p><Spinner /> {t('app.loading')}</p>
        {:else if shown.length === 0}
            <p>{t('assets.none')}</p>
        {:else}
            <!-- svelte-ignore a11y_no_noninteractive_tabindex (a wide table scrolls with the keyboard too) -->
            <div class="scroll" role="region" aria-label={type.name} tabindex="0">
                <table>
                    <thead>
                        <tr>
                            <th scope="col">{t('field.Asset.number')}</th>
                            {#each fields as field (field.key)}<th scope="col">{field.label}</th>{/each}
                        </tr>
                    </thead>
                    <tbody>
                        {#each shown as { asset, cells, open } (asset.id)}
                            <tr>
                                <th scope="row">
                                    <a href={`#/assets/${asset.id}`}>{asset.number}</a>
                                    {#if open > 0}<span class="todo">
                                            {t('assets.toDoCount', { count: open })}
                                        </span>{/if}
                                    {#if asset.openDamages > 0}<span class="todo">
                                            {t('damages.count', { count: asset.openDamages })}
                                        </span>{/if}
                                </th>
                                {#each cells as cell, i (fields[i]?.key)}<td>{cell}</td>{/each}
                            </tr>
                        {/each}
                    </tbody>
                </table>
            </div>
        {/if}
        {#if assets.hasMore}
            <div>
                <Button variant="secondary" loading={assets.loading} onclick={() => void assets.more()}>
                    {t('assets.more')}
                </Button>
            </div>
        {/if}
    {/if}
</section>

<Dialog bind:open={adding} title={t('command.AddAsset')}>
    <form id="add-asset" class="form" onsubmit={(e) => void create(e)}>
        <p class="meta">{type?.name}</p>
        <TextField
            label={t('field.Asset.number')}
            hint={t('assets.numberHint')}
            bind:value={number}
            required
            maxlength={60}
            autocomplete="off"
            error={add.code ? t(add.code) : undefined}
        />
    </form>
    {#snippet footer()}
        <Button variant="secondary" onclick={() => (adding = false)}>{t('assets.cancel')}</Button>
        <Button type="submit" form="add-asset" loading={add.pending} disabled={!number.trim()}>
            {t('command.AddAsset')}
        </Button>
    {/snippet}
</Dialog>

<style>
    .assets,
    .form {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
    }
    header {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 1rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0 auto 0 0;
    }
    .filters {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr));
        gap: 0.75rem;
        max-width: 52rem;
    }
    .scroll {
        overflow-x: auto;
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
    }
    table {
        border-collapse: collapse;
        width: 100%;
    }
    th,
    td {
        text-align: left;
        vertical-align: top;
        padding: 0.6rem 0.75rem;
        white-space: nowrap;
    }
    td {
        max-width: 20rem;
        overflow: hidden;
        text-overflow: ellipsis;
    }
    tbody tr {
        border-top: 1px solid var(--t-color-border);
    }
    thead th {
        color: var(--t-color-fg-muted);
        font-size: 0.9rem;
    }
    .todo {
        margin-left: 0.5rem;
        padding: 0.1rem 0.4rem;
        border-radius: 4px;
        background: var(--wb-warning-tint);
        color: var(--t-color-warning);
        font-size: 0.85rem;
    }
    .meta {
        color: var(--t-color-fg-muted);
        margin: 0;
    }
    p {
        margin: 0;
    }
</style>
