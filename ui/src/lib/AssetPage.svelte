<!--
  @component
  One asset (W-49): what is known about it now, what somebody still has to fill in, and every change with who made it, when
  and why. An admin edits it here; only the fields changed in the form are sent, so two people don't undo each other.
-->
<script lang="ts">
    import { Button, Dialog, getMessages, getToasts, Spinner, TextField } from '@clorat/tarol-design';
    import { action, getTarol, query } from '@clorat/tarol-svelte';
    import { limits, requests, type AssetChange, type AssetDetails, type AssetId, type AssetTypeDetails } from './api';
    import { changesOf, entryOf, problemOf, toDos, written, type Entry } from './assets';
    import AssetDamages from './AssetDamages.svelte';
    import FieldInput from './FieldInput.svelte';

    const { id, admin, locale }: { id: string; admin: boolean; locale: string } = $props();
    const t = getMessages();
    const toasts = getToasts();
    const asset = $derived(id as AssetId);

    const details = query<AssetDetails>(() => requests.assetDetails({ asset }));
    const type = query<AssetTypeDetails>(() =>
        details.value ? requests.assetTypeDetails({ assetType: details.value.type }) : null,
    );
    const save = action(requests.saveAssetValues);
    const renumber = action(requests.changeAssetNumber);
    const retire = action(requests.retireAsset);
    const reactivate = action(requests.reactivateAsset);

    const fields = $derived(type.value?.fields ?? []);
    const values = $derived(details.value?.values ?? []);
    const open = $derived(toDos(fields, values));
    const words = $derived({ yes: t('run.yes'), no: t('run.no') });
    const inUse = $derived(details.value?.state === 'InUse');
    // a retired field shows while it still holds something
    const shown = $derived(fields.filter((f) => !f.retired || values.some((v) => v.field === f.key)));

    let editing = $state(false);
    // only what somebody touched: a field that isn't in here isn't sent
    let entries = $state<Record<string, Entry>>({});
    let reason = $state('');
    const changes = $derived(changesOf(fields, values, entries));
    const wrong = $derived(
        changes.some((v) => {
            const field = fields.find((f) => f.key === v.field);
            return field !== undefined && entryOf(v) !== null && problemOf(field, v) !== 'Fits';
        }),
    );

    function edit(): void {
        entries = {};
        reason = '';
        save.reset();
        editing = true;
    }

    async function store(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        const d = details.value;
        if (!d || wrong || changes.length === 0) return;
        const result = await save.run({
            asset,
            type: d.type,
            values: changes,
            reason: reason.trim() === '' ? null : reason.trim(),
        });
        if (result?.ok) {
            await details.refresh();
            editing = false;
            toasts.show(t('assets.saved'), { kind: 'success' });
        }
    }

    let renaming = $state(false);
    let number = $state('');

    async function changeNumber(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        const result = await renumber.run({ asset, number: number.trim() });
        if (result?.ok) {
            await details.refresh();
            renaming = false;
        }
    }

    async function turn(what: typeof retire | typeof reactivate): Promise<void> {
        await what.run({ asset });
        await details.refresh();
    }

    // the history: who it was by name where the users directory knows one, else the id
    const { client } = getTarol();
    const history = $derived([...(details.value?.history ?? [])].reverse());
    let names = $state<Record<string, string>>({});
    $effect(() => {
        const ids = [...new Set(history.map((c) => c.by))].slice(0, limits.tarolUsers.id.maxItems);
        if (ids.length === 0) return;
        const { path, query: asked } = requests.tarolUsers({ id: ids });
        void client
            .read<{ items: { id: string; name: string }[] }>(path, asked ? { query: asked } : {})
            .then((read) => {
                if (read.ok) names = Object.fromEntries(read.value.items.map((p) => [p.id, p.name]));
            });
    });
    const time = $derived(
        new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23' }),
    );

    function what(change: AssetChange): string {
        if (change.action === 'NumberChanged') return t('assets.renumbered', { number: change.renumbered ?? '' });
        if (change.damage !== null)
            return `${t(`enum.AssetAction.${change.action}`)}: ${t('damages.one', { number: change.damage, what: change.text ?? '' })}`;
        if (change.action !== 'Filled') return t(`enum.AssetAction.${change.action}`);
        const field = fields.find((f) => f.key === change.field);
        const label = field?.label ?? change.field ?? '';
        return entryOf(change) === null
            ? t('assets.emptied', { label })
            : `${label}: ${written(field, change, words, locale)}`;
    }
</script>

{#if details.value && type.value}
    {@const d = details.value}
    <section class="asset">
        <a href="#/assets">{t('assets.back')}</a>
        <header>
            <h1>{d.number}</h1>
            <span class="meta">{type.value.name} · {t(`state.Asset.${d.state}`)}</span>
        </header>
        {#if open.length > 0 && inUse}
            <div class="todo" role="note">
                <h2>{t('assets.toDo')}</h2>
                <ul>
                    {#each open as item (item.field.key)}
                        <li>{t(`assets.${item.what}`, { label: item.field.label })}</li>
                    {/each}
                </ul>
            </div>
        {/if}
        {#if editing}
            <form class="card" onsubmit={(e) => void store(e)}>
                {#each shown as field (field.key)}
                    {@const stored = entryOf(values.find((v) => v.field === field.key))}
                    {#if field.retired}
                        <p>
                            {t('assets.retiredField', { label: field.label })}
                            {#if field.key in entries}
                                {t('assets.willBeEmptied')}
                            {:else}
                                <Button variant="secondary" onclick={() => (entries[field.key] = null)}>
                                    {t('assets.clear', { label: field.label })}
                                </Button>
                            {/if}
                        </p>
                    {:else}
                        <FieldInput
                            {field}
                            bind:entry={
                                () => (field.key in entries ? (entries[field.key] ?? null) : stored),
                                (v) => (entries[field.key] = v)
                            }
                        />
                    {/if}
                {/each}
                <TextField
                    label={t('field.Asset.reason')}
                    hint={t('assets.reasonHint')}
                    bind:value={reason}
                    maxlength={1000}
                />
                {#if save.code}<p class="error" role="alert">{t(save.code)}</p>{/if}
                <div class="buttons">
                    <Button type="submit" loading={save.pending} disabled={wrong || changes.length === 0}>
                        {t('command.SaveAssetValues')}
                    </Button>
                    <Button variant="secondary" onclick={() => (editing = false)}>{t('assets.cancel')}</Button>
                </div>
            </form>
        {:else}
            {#if shown.length === 0}
                <p class="meta">{t(admin ? 'assets.noFields' : 'assets.noFieldsWorker')}</p>
            {:else}
                <dl class="card">
                    {#each shown as field (field.key)}
                        {@const value = values.find((v) => v.field === field.key)}
                        <div>
                            <dt>{field.label}{field.retired ? ` (${t('field.AssetField.retired')})` : ''}</dt>
                            <dd class:meta={!value}>
                                {value ? written(field, value, words, locale) : t('assets.empty')}
                            </dd>
                        </div>
                    {/each}
                </dl>
            {/if}
            {#if admin}
                <div class="buttons">
                    {#if inUse}
                        {#if shown.length > 0}<Button onclick={edit}>{t('assets.edit')}</Button>{/if}
                        <Button
                            variant="secondary"
                            onclick={() => {
                                number = d.number;
                                renumber.reset();
                                renaming = true;
                            }}
                        >
                            {t('command.ChangeAssetNumber')}
                        </Button>
                        <Button variant="secondary" loading={retire.pending} onclick={() => void turn(retire)}>
                            {t('command.RetireAsset')}
                        </Button>
                    {:else}
                        <Button loading={reactivate.pending} onclick={() => void turn(reactivate)}>
                            {t('command.ReactivateAsset')}
                        </Button>
                    {/if}
                    <a href={`#/asset-types/${d.type}`}>{t('assets.fieldsOf', { type: type.value.name })}</a>
                </div>
                {#if retire.code ?? reactivate.code}
                    <p class="error" role="alert">{t(retire.code ?? reactivate.code ?? '')}</p>
                {/if}
            {/if}
        {/if}
        <AssetDamages
            {asset}
            damages={d.damages}
            editable={admin && inUse}
            {locale}
            onchange={() => details.refresh()}
        />
        <h2>{t('field.Asset.history')}</h2>
        <ol class="history">
            {#each history as change, i (history.length - i)}
                <li>
                    <span class="what">{what(change)}</span>
                    <span class="meta">
                        {names[change.by] ?? change.by},
                        <time datetime={change.at}>{time.format(new Date(change.at))}</time>
                    </span>
                    {#if change.run}
                        <a href={`#/runs/${change.run}/fill`}>
                            {t('assets.fromChecklist', { reference: change.reference ?? '' })}
                        </a>
                    {/if}
                    {#if change.reason}<span>{t('trail.reason', { reason: change.reason })}</span>{/if}
                </li>
            {/each}
        </ol>
    </section>

    <Dialog bind:open={renaming} title={t('command.ChangeAssetNumber')}>
        <form id="change-number" onsubmit={(e) => void changeNumber(e)}>
            <TextField
                label={t('field.Asset.number')}
                bind:value={number}
                required
                maxlength={60}
                error={renumber.code ? t(renumber.code) : undefined}
            />
        </form>
        {#snippet footer()}
            <Button variant="secondary" onclick={() => (renaming = false)}>{t('assets.cancel')}</Button>
            <Button type="submit" form="change-number" loading={renumber.pending} disabled={!number.trim()}>
                {t('command.ChangeAssetNumber')}
            </Button>
        {/snippet}
    </Dialog>
{:else if details.violation ?? type.violation}
    {@const violation = details.violation ?? type.violation}
    <p role="alert">{t(violation?.kind === 'error' ? violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .asset,
    form.card {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 44rem;
    }
    header {
        display: flex;
        flex-wrap: wrap;
        align-items: baseline;
        gap: 0.75rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
        overflow-wrap: anywhere;
    }
    h2 {
        font-size: 1rem;
        margin: 0;
    }
    p {
        margin: 0;
    }
    .card {
        margin: 0;
        padding: 1rem;
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
    }
    dl > div {
        display: grid;
        grid-template-columns: minmax(8rem, 14rem) 1fr;
        gap: 0.75rem;
        padding: 0.4rem 0;
    }
    dt {
        color: var(--t-color-fg-muted);
    }
    dd {
        margin: 0;
        overflow-wrap: anywhere;
    }
    .todo {
        padding: 0.75rem 1rem;
        border-radius: 8px;
        background: var(--wb-warning-tint);
    }
    .todo ul {
        margin: 0.25rem 0 0;
        padding-left: 1.25rem;
    }
    .buttons {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 0.5rem 0.75rem;
    }
    .history {
        list-style: none;
        margin: 0;
        padding: 0;
    }
    .history li {
        display: flex;
        flex-direction: column;
        padding: 0.5rem 0;
        border-top: 1px solid var(--t-color-border);
        overflow-wrap: anywhere;
    }
    .what {
        font-weight: 600;
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
    .error {
        color: var(--t-color-danger);
    }
</style>
