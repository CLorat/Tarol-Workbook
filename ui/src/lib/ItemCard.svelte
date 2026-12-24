<!--
  @component
  One item of a checklist as a worker answers it on a phone: big buttons for a tick, yes/no and a choice, a field with Save
  for a number, a count, a text and a date. An answer outside what the item expects (a deviation) asks for a note before it
  is saved, as the server requires one. Saving calls `onanswer`; the server decides, and its refusal shows at the item.
-->
<script lang="ts">
    import { Button, getMessages, ScanInput } from '@clorat/tarol-design';
    import {
        deviates,
        done,
        expected,
        fits,
        many,
        normalizeNumber,
        shown,
        type Given,
        type Item,
        problems,
        textRules,
    } from './checklist';

    const {
        item,
        answerKey = item.key,
        answer,
        disabled = false,
        pending = false,
        error,
        notice,
        fills = [],
        duplicate,
        differs,
        elsewhere,
        day,
        onanswer,
        onclear,
    }: {
        item: Item;
        /** Where its answer is stored: `pallet.3.label` in a repeat's instance; the item's key otherwise. */
        answerKey?: string;
        answer: Given | undefined;
        disabled?: boolean;
        pending?: boolean;
        error?: string | undefined;
        /** What the last scan left for the worker (a split's part outside what its question expects). */
        notice?: string | undefined;
        /** The questions a scan's code fills (its split), by label. */
        fills?: readonly string[];
        /** For a unique question: where an earlier instance gave this answer already ("Pallet 1"), or undefined. */
        duplicate?: ((value: string) => string | undefined) | undefined;
        /** For a `same as` pair: the other answer given earlier that this one differs from ("SSCC: 3401…"), or undefined. */
        differs?: ((value: string) => string | undefined) | undefined;
        /** For a `unique across runs` question: the other run that gave this answer ("Run TO-1 (2026-12-20, Kim)"), asked of the server. */
        elsewhere?: ((value: string) => Promise<string | undefined>) | undefined;
        /** The run's day (yyyy-mm-dd), from which a date's range counts. */
        day?: string | undefined;
        /** Saves the answer: whether it was saved (not when no reason was given for a change, or the server refused). */
        onanswer: (value: string, note: string | null) => boolean | Promise<boolean>;
        onclear: () => void;
    } = $props();
    const t = getMessages();

    // what the worker is entering, before it is saved: starts from the saved answer
    // svelte-ignore state_referenced_locally
    let draft = $state(answer?.value ?? '');
    // svelte-ignore state_referenced_locally
    let note = $state(answer?.note ?? '');
    let invalid = $state<string | null>(null);
    let lastSaved = $state<string | undefined>(undefined);

    // a saved answer that changed on the server (another phone, a reload) replaces the draft, unless the worker is editing
    $effect(() => {
        const saved = answer?.value;
        if (saved !== lastSaved) {
            lastSaved = saved;
            draft = saved ?? '';
            note = answer?.note ?? '';
        }
    });

    // a refusal is about what was saved: typing again takes it away
    $effect(() => {
        if (draft.length >= 0) invalid = null;
    });

    const range = $derived(expected(item, day));
    const rules = $derived(textRules(item));
    // the value the draft stands for, in the API's form, or null when it is none yet
    const value = $derived.by((): string | null => {
        if (item.kind === 'Number') return normalizeNumber(draft);
        if (item.kind === 'Count') return /^\s*\d+\s*$/.test(draft) ? draft.trim() : null;
        if (item.kind === 'Text' || item.kind === 'Scan') {
            const text = item.capitals ? draft.trim().toUpperCase() : draft.trim();
            return text === '' ? null : text;
        }
        return draft === '' ? null : draft;
    });
    // what the server said about another run with this answer (unique across runs), for the value it was asked about
    let seen = $state<{ value: string; where: string | undefined } | null>(null);
    async function look(chosen: string): Promise<string | undefined> {
        if (!elsewhere) return undefined;
        if (seen?.value === chosen) return seen.where;
        const where = await elsewhere(chosen);
        seen = { value: chosen, where };
        return where;
    }
    // asked while the worker types, a moment after the last key
    $effect(() => {
        const chosen = value;
        if (!elsewhere || chosen === null || !fits(item, chosen) || seen?.value === chosen) return;
        const timer = setTimeout(() => void look(chosen), 300);
        return () => {
            clearTimeout(timer);
        };
    });
    const before = $derived(value !== null && seen?.value === value ? seen.where : undefined);

    // a deviation: outside what the item expects, (unique) an earlier instance's answer, not the same as its pair, or (on the
    // phone only: the server can't know it in the change) another run's answer
    function deviating(chosen: string): boolean {
        return (
            fits(item, chosen) &&
            (deviates(item, chosen, day) ||
                duplicate?.(chosen) !== undefined ||
                differs?.(chosen) !== undefined ||
                (seen?.value === chosen && seen.where !== undefined))
        );
    }
    const deviation = $derived(value !== null && deviating(value));
    const twin = $derived(value === null ? undefined : duplicate?.(value));
    const other = $derived(value === null ? undefined : differs?.(value));
    const changed = $derived(value !== (answer?.value ?? null) || (note.trim() || null) !== (answer?.note ?? null));
    const answered = $derived(answer !== undefined);

    async function save(chosen: string | null = value): Promise<void> {
        invalid = null;
        if (chosen === null || !fits(item, chosen)) {
            invalid =
                item.kind === 'Number'
                    ? t('run.invalidNumber')
                    : item.kind === 'Count'
                      ? t('run.invalidCount')
                      : chosen !== null && problems(item, chosen).includes('check')
                        ? t('run.invalidCheck')
                        : chosen !== null && item.list && problems(item, chosen).includes('list')
                          ? t('run.notInList', { list: item.list.name })
                          : chosen !== null && rules.length > 0
                            ? t('run.invalidText', { rules: rules.join(', ') })
                            : t('run.empty');
            return;
        }
        const explained = note.trim() === '' ? null : note.trim();
        // a scanner saves at once: ask about other runs first
        if (elsewhere) await look(chosen);
        // a deviation waits for its note; the note field shows below
        if (deviating(chosen) && explained === null) {
            draft = chosen;
            return;
        }
        // not saved (no reason for the change, a refusal): show the saved answer again
        void Promise.resolve(onanswer(chosen, explained)).then((saved) => {
            if (!saved) {
                draft = answer?.value ?? '';
                note = answer?.note ?? '';
            }
        });
    }

    function choose(option: string): void {
        draft = option;
        if (!deviating(option)) note = '';
        void save(option);
    }

    function toggle(option: string): void {
        const chosen = many(draft);
        draft = (chosen.includes(option) ? chosen.filter((c) => c !== option) : [...chosen, option])
            .sort((a, b) => item.options.indexOf(a) - item.options.indexOf(b))
            .join('\n');
    }

    const choices = $derived(
        item.kind === 'YesNo'
            ? [
                  { value: 'yes', label: t('run.yes') },
                  { value: 'no', label: t('run.no') },
              ]
            : item.options.map((o) => ({ value: o, label: o })),
    );
    const typed = $derived(
        item.kind === 'Number' ||
            item.kind === 'Count' ||
            item.kind === 'Text' ||
            item.kind === 'Scan' ||
            item.kind === 'Date',
    );
</script>

<article
    class="item"
    class:answered
    class:deviation={answer !== undefined && deviating(answer.value)}
    id={`item-${answerKey}`}
    aria-busy={pending}
>
    <header>
        <h3>
            {item.label}
            {#if item.optional}<span class="optional">({t('run.optional')})</span>{/if}
        </h3>
        {#if answered && !typed && item.kind !== 'ManyOf'}
            <span class="check" aria-hidden="true">✓</span>
        {/if}
    </header>
    {#if item.hint}<p class="hint">{item.hint}</p>{/if}
    {#if fills.length > 0}
        <p class="hint">
            {t(item.optional ? 'run.fillsHelper' : 'run.fills', { questions: fills.join(', ') })}
        </p>
    {/if}
    {#if answered && !disabled}<p class="locked">{t('run.locked')}</p>{/if}
    {#if range && !deviation}<p class="expected">{t('run.expected', { range })}</p>{/if}
    {#if rules.length > 0 && !invalid}<p class="expected">{t('run.rules', { rules: rules.join(', ') })}</p>{/if}

    {#if item.kind === 'Check'}
        <button
            type="button"
            class="choice wide"
            aria-pressed={answer?.value === done}
            {disabled}
            onclick={() => {
                if (answer?.value === done) onclear();
                else choose(done);
            }}
        >
            {answer?.value === done ? '✓ ' : ''}{t('run.done')}
        </button>
    {:else if item.kind === 'YesNo' || item.kind === 'OneOf'}
        <div class="choices" role="group" aria-label={item.label}>
            {#each choices as choice (choice.value)}
                <button
                    type="button"
                    class="choice"
                    aria-pressed={draft === choice.value}
                    {disabled}
                    onclick={() => {
                        choose(choice.value);
                    }}
                >
                    {choice.label}
                </button>
            {/each}
        </div>
    {:else if item.kind === 'ManyOf'}
        <div class="choices" role="group" aria-label={item.label}>
            {#each item.options as option (option)}
                <button
                    type="button"
                    class="choice"
                    aria-pressed={many(draft).includes(option)}
                    {disabled}
                    onclick={() => {
                        toggle(option);
                    }}
                >
                    {option}
                </button>
            {/each}
        </div>
    {:else}
        <!-- svelte-ignore a11y_no_noninteractive_element_interactions (the form only hears the Enter that bubbles up from its
             scan input, which is the input's own keyboard use; ScanInput has no callback for it, upstream-suggestions WS-17) -->
        <form
            class="typed"
            onsubmit={(e) => {
                e.preventDefault();
                void save();
            }}
            onkeydown={(e) => {
                // ScanInput turns a scanner's closing Enter into "go to the next field"; a card has one field, so it saves
                if (item.kind === 'Scan' && e.key === 'Enter' && !e.isComposing && e.target instanceof HTMLInputElement)
                    void save();
            }}
        >
            {#if item.kind === 'Scan'}
                <!-- typed, typed by a scanner (Zebra DataWedge: the code, then Enter; the form hears the Enter) or read
                     with the camera: each saves at once -->
                <div class="scan">
                    <ScanInput
                        id={`input-${answerKey}`}
                        label={t('run.code')}
                        formats={item.options}
                        bind:value={draft}
                        {disabled}
                        onscan={(code) => {
                            void save(item.capitals ? code.trim().toUpperCase() : code.trim());
                        }}
                    />
                </div>
            {:else if item.kind === 'Text'}
                <label class="visually-hidden" for={`input-${answerKey}`}>{item.label}</label>
                <input
                    id={`input-${answerKey}`}
                    type="text"
                    bind:value={draft}
                    {disabled}
                    autocomplete="off"
                    autocapitalize={item.capitals ? 'characters' : undefined}
                    inputmode={item.digits ? 'numeric' : undefined}
                    list={item.list?.values ? `values-${answerKey}` : undefined}
                />
                <!-- a value list (W-27): the phone offers its values while the worker types -->
                {#if item.list?.values}
                    <datalist id={`values-${answerKey}`}>
                        {#each item.list.values as option (option)}<option value={option}></option>{/each}
                    </datalist>
                {/if}
            {:else if item.kind === 'Date'}
                <label class="visually-hidden" for={`input-${answerKey}`}>{item.label}</label>
                <input id={`input-${answerKey}`} type="date" bind:value={draft} {disabled} />
            {:else}
                <label class="visually-hidden" for={`input-${answerKey}`}>{item.label}</label>
                <input
                    id={`input-${answerKey}`}
                    type="text"
                    inputmode={item.kind === 'Count' ? 'numeric' : 'decimal'}
                    bind:value={draft}
                    {disabled}
                    autocomplete="off"
                />
                {#if item.unit}<span class="unit">{item.unit}</span>{/if}
            {/if}
            {#if !deviation}
                <Button type="submit" variant="primary" disabled={disabled || !changed} loading={pending}>
                    {t('run.save')}
                </Button>
            {/if}
        </form>
    {/if}

    {#if deviation}
        <div class="note">
            <p class="warning" role="status">
                {twin
                    ? t('run.duplicate', { where: twin })
                    : before
                      ? t('run.elsewhere', { where: before })
                      : other
                        ? t('run.differs', { other })
                        : t('run.deviation', { range: range ?? '' })}
            </p>
            <label for={`note-${answerKey}`}>{t('run.note')}</label>
            <textarea id={`note-${answerKey}`} bind:value={note} rows="2" placeholder={t('run.noteHint')} {disabled}
            ></textarea>
            <Button
                variant="primary"
                disabled={disabled || note.trim() === '' || !changed}
                loading={pending}
                onclick={() => {
                    void save();
                }}
            >
                {t('run.save')}
            </Button>
        </div>
    {:else if item.kind === 'ManyOf'}
        <div class="row">
            <Button
                variant="primary"
                disabled={disabled || !changed || value === null}
                loading={pending}
                onclick={() => {
                    void save();
                }}
            >
                {t('run.save')}
            </Button>
        </div>
    {/if}

    {#if invalid}<p class="error" role="alert">{invalid}</p>{/if}
    {#if error}<p class="error" role="alert">{error}</p>{/if}
    {#if notice}<p class="warning" role="status">{notice}</p>{/if}
    {#if answer && (typed || item.kind === 'ManyOf') && !changed}
        <p class="saved">✓ {shown(item, answer.value)}</p>
    {/if}
    {#if answer && item.optional && !disabled}
        <button type="button" class="link" onclick={onclear}>{t('run.clear')}</button>
    {/if}
</article>

<style>
    .item {
        border: 1px solid var(--t-color-border, #d0d4da);
        border-left: 4px solid var(--t-color-border, #d0d4da);
        border-radius: 8px;
        padding: 0.75rem 0.9rem;
        background: var(--t-color-surface, #fff);
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
    }
    .locked {
        margin: 0.1rem 0 0.3rem;
        font-size: 0.8rem;
        color: var(--t-color-muted, #5f6b7a);
    }
    .item.answered {
        border-left-color: #2e7d32;
    }
    .item.deviation {
        border-left-color: #c62828;
        background: #fff6f5;
    }
    header {
        display: flex;
        justify-content: space-between;
        gap: 0.5rem;
    }
    h3 {
        margin: 0;
        font-size: 1.05rem;
        font-weight: 600;
        line-height: 1.3;
    }
    .optional {
        font-weight: 400;
        color: var(--t-color-text-muted, #5f6368);
        font-size: 0.9rem;
    }
    .check {
        color: #2e7d32;
        font-size: 1.2rem;
    }
    .hint,
    .expected,
    .saved {
        margin: 0;
        font-size: 0.9rem;
        color: var(--t-color-text-muted, #5f6368);
    }
    .hint {
        white-space: pre-line;
    }
    .saved {
        color: #2e7d32;
        font-weight: 600;
    }
    .choices {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
    }
    .choice {
        min-height: 48px;
        min-width: 5.5rem;
        padding: 0.5rem 1rem;
        font: inherit;
        font-size: 1rem;
        border: 2px solid var(--t-color-border, #c4c9d0);
        border-radius: 8px;
        background: #fff;
        cursor: pointer;
        flex: 1 1 auto;
    }
    .choice.wide {
        width: 100%;
    }
    .choice[aria-pressed='true'] {
        border-color: var(--t-color-accent, #b4500a);
        background: var(--t-color-accent, #b4500a);
        color: #fff;
        font-weight: 600;
    }
    .choice:disabled {
        cursor: default;
        opacity: 0.7;
    }
    .typed {
        display: flex;
        gap: 0.5rem;
        align-items: center;
    }
    /* a scan field has its label above the input: Save lines up with the input */
    .typed:has(.scan) {
        align-items: end;
    }
    .scan {
        flex: 1;
        min-width: 0;
    }
    .typed input {
        flex: 1;
        min-width: 0;
        min-height: 44px;
        font: inherit;
        font-size: 1.05rem;
        padding: 0.4rem 0.6rem;
        border: 2px solid var(--t-color-border, #c4c9d0);
        border-radius: 8px;
    }
    .unit {
        font-weight: 600;
    }
    .note {
        display: flex;
        flex-direction: column;
        gap: 0.4rem;
    }
    .note textarea {
        font: inherit;
        font-size: 1rem;
        padding: 0.4rem 0.6rem;
        border: 2px solid #c62828;
        border-radius: 8px;
    }
    .warning {
        margin: 0;
        color: #b71c1c;
        font-weight: 600;
    }
    .error {
        margin: 0;
        color: #b71c1c;
    }
    .row {
        display: flex;
    }
    .link {
        align-self: flex-start;
        background: none;
        border: 0;
        padding: 0.25rem 0;
        color: var(--t-color-accent, #b4500a);
        text-decoration: underline;
        font: inherit;
        cursor: pointer;
    }
    .visually-hidden {
        position: absolute;
        width: 1px;
        height: 1px;
        overflow: hidden;
        clip: rect(0 0 0 0);
        white-space: nowrap;
    }
</style>
