<!--
  @component
  The input of one field of an asset (W-49), by the field's kind. What is wrong shows at the field while it is typed; the
  server refuses the same.
-->
<script lang="ts">
    import { DateField, getMessages, NumberField, Select, TextField } from '@clorat/tarol-design';
    import type { AssetField } from './api';
    import { formatText } from './checklist';
    import { codes, entryOf, formatOf, problemOf, valueOf, type Entry } from './assets';

    let { field, entry = $bindable() }: { field: AssetField; entry: Entry } = $props();
    const t = getMessages();

    const label = $derived(field.unit ? `${field.label} (${field.unit})` : field.label);
    const limits = $derived(
        field.min !== null && field.max !== null
            ? t('assets.between', { min: field.min, max: field.max })
            : field.min !== null
              ? t('assets.atLeast', { min: field.min })
              : field.max !== null
                ? t('assets.atMost', { max: field.max })
                : undefined,
    );
    const value = $derived(valueOf(field, entry));
    const problem = $derived(entryOf(value) === null ? 'Fits' : problemOf(field, value));
    const error = $derived(problem === 'Fits' ? undefined : t(codes[problem]));
    // an entry that was taken off the choices stays readable until another one is picked
    const choices = $derived(
        typeof entry === 'string' && !field.choices.includes(entry) ? [entry, ...field.choices] : field.choices,
    );
    const format = $derived(formatOf(field));
    const text = $derived(typeof entry === 'string' ? entry : null);
</script>

{#if field.kind === 'WholeNumber' || field.kind === 'DecimalNumber'}
    <NumberField
        {label}
        hint={limits}
        {error}
        step={field.kind === 'WholeNumber' ? '1' : 'any'}
        bind:value={() => (typeof entry === 'number' ? entry : null), (v) => (entry = v ?? null)}
    />
{:else if field.kind === 'CalendarDate'}
    <DateField {label} {error} bind:value={() => text, (v) => (entry = v)} />
{:else if field.kind === 'YesNo'}
    <Select
        {label}
        {error}
        anyLabel={t('assets.empty')}
        options={[
            { value: 'yes', label: t('run.yes') },
            { value: 'no', label: t('run.no') },
        ]}
        bind:value={
            () => (entry === true ? 'yes' : entry === false ? 'no' : null),
            (v) => (entry = v === null ? null : v === 'yes')
        }
    />
{:else if field.kind === 'Choice'}
    <Select
        {label}
        {error}
        anyLabel={t('assets.empty')}
        options={choices.map((c) => ({ value: c, label: c }))}
        bind:value={() => text, (v) => (entry = v)}
    />
{:else}
    <TextField
        {label}
        hint={format && formatText(format)}
        {error}
        maxlength={2000}
        bind:value={() => text ?? '', (v) => (entry = v)}
    />
{/if}
