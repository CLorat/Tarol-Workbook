<!--
  @component
  One asset type and its fields (W-49), for admins. A field's kind is chosen once; everything else about it may change, and a
  field is retired, never deleted, so what was filled in stays readable.
-->
<script lang="ts">
    import {
        Button,
        Checkbox,
        Dialog,
        getMessages,
        NumberField,
        Select,
        Spinner,
        TextField,
    } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type AssetField, type AssetTypeDetails, type AssetTypeId, type FieldKind } from './api';
    import { formatOf, freshKey } from './assets';
    import { formatText } from './checklist';

    const { id }: { id: string } = $props();
    const t = getMessages();
    const assetType = $derived(id as AssetTypeId);
    const details = query<AssetTypeDetails>(() => requests.assetTypeDetails({ assetType }));
    const add = action(requests.addAssetField);
    const change = action(requests.changeAssetField);
    const retireField = action(requests.retireAssetField);
    const restoreField = action(requests.restoreAssetField);
    const rename = action(requests.renameAssetType);
    const retire = action(requests.retireAssetType);
    const reactivate = action(requests.reactivateAssetType);

    const kinds: readonly FieldKind[] = ['FreeText', 'WholeNumber', 'DecimalNumber', 'CalendarDate', 'YesNo', 'Choice'];
    const fields = $derived(details.value?.fields ?? []);
    const active = $derived(details.value?.state === 'Active');

    // the field's form: a new one, or the one being changed
    let formOpen = $state(false);
    let changing = $state<AssetField | null>(null);
    let label = $state('');
    let kind = $state<FieldKind>('FreeText');
    let unit = $state('');
    let required = $state(false);
    let min = $state<number | null>(null);
    let max = $state<number | null>(null);
    let choices = $state('');
    let pattern = $state('');
    let meaning = $state('');
    const numeric = $derived(kind === 'WholeNumber' || kind === 'DecimalNumber');
    const entries = $derived([
        ...new Set(
            choices
                .split('\n')
                .map((c) => c.trim())
                .filter(Boolean),
        ),
    ]);
    const sending = $derived(changing ? change : add);

    function start(field: AssetField | null): void {
        changing = field;
        label = field?.label ?? '';
        kind = field?.kind ?? 'FreeText';
        unit = field?.unit ?? '';
        required = field?.required ?? false;
        min = field?.min ?? null;
        max = field?.max ?? null;
        choices = field?.choices.join('\n') ?? '';
        pattern = field?.pattern ?? '';
        meaning = field?.meaning ?? '';
        add.reset();
        change.reset();
        formOpen = true;
    }

    async function store(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        // what the kind doesn't have is not sent, also when it was typed before the kind was changed
        const definition = {
            assetType,
            label: label.trim(),
            unit: numeric && unit.trim() !== '' ? unit.trim() : null,
            required,
            min: numeric ? min : null,
            max: numeric ? max : null,
            choices: kind === 'Choice' ? entries : [],
            pattern: kind === 'FreeText' ? pattern.trim() || null : null,
            meaning: kind === 'FreeText' ? meaning.trim() || null : null,
        };
        const result = changing
            ? await change.run({ ...definition, key: changing.key })
            : await add.run({ ...definition, key: freshKey(label, fields), kind });
        if (result?.ok) {
            await details.refresh();
            formOpen = false;
        }
    }

    async function turn(what: typeof retireField | typeof restoreField, field: AssetField): Promise<void> {
        await what.run({ assetType, key: field.key });
        await details.refresh();
    }

    let renaming = $state(false);
    let name = $state('');

    async function changeName(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        const result = await rename.run({ assetType, name: name.trim() });
        if (result?.ok) {
            await details.refresh();
            renaming = false;
        }
    }

    async function turnType(what: typeof retire | typeof reactivate): Promise<void> {
        await what.run({ assetType });
        await details.refresh();
    }

    function facts(field: AssetField): string {
        const out = [t(`enum.FieldKind.${field.kind}`)];
        if (field.unit) out.push(field.unit);
        if (field.min !== null && field.max !== null) out.push(t('assets.between', { min: field.min, max: field.max }));
        else if (field.min !== null) out.push(t('assets.atLeast', { min: field.min }));
        else if (field.max !== null) out.push(t('assets.atMost', { max: field.max }));
        if (field.choices.length > 0) out.push(field.choices.join(' / '));
        const format = formatOf(field);
        if (format) out.push(formatText(format));
        if (field.required) out.push(t('field.AssetField.required'));
        if (field.retired) out.push(t('field.AssetField.retired'));
        return out.join(' · ');
    }
    const code = $derived(retireField.code ?? restoreField.code ?? retire.code ?? reactivate.code);
</script>

{#if details.value}
    {@const d = details.value}
    <section>
        <a href="#/asset-types">{t('assets.backTypes')}</a>
        <h1>{d.name}</h1>
        {#if !active}<p class="meta">{t('AssetType.AssetTypeRetired')}</p>{/if}
        {#if fields.length === 0}<p class="meta">{t('assets.noFieldsYet')}</p>{/if}
        <ul>
            {#each fields as field (field.key)}
                <li>
                    <div>
                        <strong class:meta={field.retired}>{field.label}</strong>
                        <span class="meta">{facts(field)}</span>
                    </div>
                    {#if active}
                        <div class="buttons">
                            {#if field.retired}
                                <Button
                                    variant="secondary"
                                    aria-label={t('assets.restoreField', { label: field.label })}
                                    onclick={() => void turn(restoreField, field)}
                                >
                                    {t('assets.restore')}
                                </Button>
                            {:else}
                                <Button
                                    variant="secondary"
                                    aria-label={t('assets.changeField', { label: field.label })}
                                    onclick={() => {
                                        start(field);
                                    }}
                                >
                                    {t('assets.change')}
                                </Button>
                                <Button
                                    variant="ghost"
                                    aria-label={t('assets.retireField', { label: field.label })}
                                    onclick={() => void turn(retireField, field)}
                                >
                                    {t('assets.retire')}
                                </Button>
                            {/if}
                        </div>
                    {/if}
                </li>
            {/each}
        </ul>
        {#if code}<p class="error" role="alert">{t(code)}</p>{/if}
        <div class="buttons">
            {#if active}
                <Button
                    onclick={() => {
                        start(null);
                    }}
                >
                    {t('command.AddAssetField')}
                </Button>
                <Button
                    variant="secondary"
                    onclick={() => {
                        name = d.name;
                        rename.reset();
                        renaming = true;
                    }}
                >
                    {t('command.RenameAssetType')}
                </Button>
                <Button variant="secondary" loading={retire.pending} onclick={() => void turnType(retire)}>
                    {t('assets.retireType')}
                </Button>
            {:else}
                <Button loading={reactivate.pending} onclick={() => void turnType(reactivate)}>
                    {t('command.ReactivateAssetType')}
                </Button>
            {/if}
        </div>
    </section>

    <Dialog
        bind:open={formOpen}
        title={changing ? t('assets.changeField', { label: changing.label }) : t('command.AddAssetField')}
    >
        <form id="asset-field" onsubmit={(e) => void store(e)}>
            <TextField
                label={t('field.AssetField.label')}
                bind:value={label}
                required
                maxlength={80}
                autocomplete="off"
            />
            {#if changing}
                <p class="meta">{t('field.AssetField.kind')}: {t(`enum.FieldKind.${kind}`)}</p>
            {:else}
                <Select
                    label={t('field.AssetField.kind')}
                    hint={t('assets.kindHint')}
                    options={kinds.map((k) => ({ value: k, label: t(`enum.FieldKind.${k}`) }))}
                    bind:value={() => kind, (v) => (kind = v)}
                />
            {/if}
            {#if numeric}
                <TextField
                    label={t('field.AssetField.unit')}
                    hint={t('assets.unitHint')}
                    bind:value={unit}
                    maxlength={20}
                />
                <div class="pair">
                    <NumberField label={t('field.AssetField.min')} step="any" bind:value={min} />
                    <NumberField label={t('field.AssetField.max')} step="any" bind:value={max} />
                </div>
            {/if}
            {#if kind === 'FreeText'}
                <TextField
                    label={t('field.AssetField.pattern')}
                    hint={t('assets.patternHint')}
                    bind:value={pattern}
                    maxlength={300}
                    autocomplete="off"
                />
                <TextField
                    label={t('field.AssetField.meaning')}
                    hint={t('assets.meaningHint')}
                    bind:value={meaning}
                    maxlength={200}
                    autocomplete="off"
                />
            {/if}
            {#if kind === 'Choice'}
                <TextField
                    label={t('field.AssetField.choices')}
                    hint={t('assets.choicesHint')}
                    multiline
                    bind:value={choices}
                />
            {/if}
            <Checkbox label={t('field.AssetField.required')} hint={t('assets.requiredHint')} bind:checked={required} />
            {#if sending.code}<p class="error" role="alert">{t(sending.code)}</p>{/if}
        </form>
        {#snippet footer()}
            <Button variant="secondary" onclick={() => (formOpen = false)}>{t('assets.cancel')}</Button>
            <Button type="submit" form="asset-field" loading={sending.pending} disabled={!label.trim()}>
                {changing ? t('command.SaveAssetValues') : t('command.AddAssetField')}
            </Button>
        {/snippet}
    </Dialog>

    <Dialog bind:open={renaming} title={t('command.RenameAssetType')}>
        <form id="rename-type" onsubmit={(e) => void changeName(e)}>
            <TextField
                label={t('field.AssetType.name')}
                bind:value={name}
                required
                maxlength={80}
                error={rename.code ? t(rename.code) : undefined}
            />
        </form>
        {#snippet footer()}
            <Button variant="secondary" onclick={() => (renaming = false)}>{t('assets.cancel')}</Button>
            <Button type="submit" form="rename-type" loading={rename.pending} disabled={!name.trim()}>
                {t('command.RenameAssetType')}
            </Button>
        {/snippet}
    </Dialog>
{:else if details.violation}
    <p role="alert">{t(details.violation.kind === 'error' ? details.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    section,
    form {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 44rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
        overflow-wrap: anywhere;
    }
    p {
        margin: 0;
    }
    ul {
        list-style: none;
        margin: 0;
        padding: 0;
    }
    li {
        display: flex;
        flex-wrap: wrap;
        justify-content: space-between;
        align-items: center;
        gap: 0.5rem;
        padding: 0.6rem 0;
        border-top: 1px solid var(--t-color-border);
    }
    li > div:first-child {
        display: flex;
        flex-direction: column;
        overflow-wrap: anywhere;
    }
    .buttons {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
    }
    .pair {
        display: grid;
        grid-template-columns: repeat(2, minmax(0, 1fr));
        gap: 0.75rem;
    }
    /* an input is as wide as its column, not as the browser's default size */
    .pair :global(input) {
        width: 100%;
        min-width: 0;
        box-sizing: border-box;
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
    .error {
        color: var(--t-color-danger);
    }
</style>
