<!--
  @component
  A checklist being filled in, made for a phone: the sections and their questions one below the other, each answer saved as
  it is given (the server keeps it, so a closed browser loses nothing), what is still open at the bottom, and Complete once
  nothing is. Questions an answer shows appear indented below it; a repeat's questions come once per instance, below a
  heading ("Pallet 2"); for rows the worker adds, buttons add and remove one. Changing or clearing a saved answer, taking a
  row away and removing a photo ask for a reason first (decision W-19). A completed run shows its answers, the PDF (also
  with the changes) and the audit trail.
-->
<script lang="ts">
    import { Button, Dialog, getMessages, Spinner, TextField } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type RunDetails, type RunId, type RunPhotoId } from './api';
    import ChecklistView from './ChecklistView.svelte';
    import ItemCard from './ItemCard.svelte';
    import PhotoCard from './PhotoCard.svelte';
    import RunPdfLink from './RunPdfLink.svelte';
    import TrailView from './TrailView.svelte';
    import {
        allItems,
        answered,
        dayOf,
        shown,
        deviatesAt,
        differsFrom,
        duplicateOf,
        enoughPhotos,
        maxInstances,
        open,
        overwrites,
        parseDefinition,
        photosByKey,
        rows,
        showing,
        showingIn,
        splitCode,
        type Split,
        type SplitError,
        type Asked,
        type Given,
        type Item,
    } from './checklist';

    const { id }: { id: string } = $props();
    const t = getMessages();

    const run = query<RunDetails>(() => requests.runDetails({ run: id as RunId }));
    const answer = action(requests.answerItem);
    const clear = action(requests.clearAnswer);
    const complete = action(requests.completeRun);
    const addPhoto = action(requests.addPhoto);
    const removePhoto = action(requests.removePhoto);

    const definition = $derived(run.value ? parseDefinition(run.value.definition) : { sections: [] });
    const answers = $derived(
        new Map<string, Given>((run.value?.answers ?? []).map((a) => [a.item, { value: a.value, note: a.note }])),
    );
    // the questions that show (a condition or a repeat can add some): groups and repeats are no questions
    const visible = $derived(
        showing(definition, answers).filter((a) => a.item.kind !== 'Group' && a.item.kind !== 'Repeat'),
    );
    // the photos of each answer key, oldest first
    const photos = $derived(photosByKey(run.value?.photos ?? []));
    const counts = $derived(new Map([...photos].map(([key, ids]) => [key, ids.length])));
    const answeredCount = $derived(
        visible.filter((a) =>
            a.item.kind === 'Photo'
                ? (counts.get(a.key) ?? 0) > 0 && enoughPhotos(a.item, counts.get(a.key) ?? 0)
                : answers.has(a.key),
        ).length,
    );
    // the run's day, from which a date's range counts
    const day = $derived(run.value ? dayOf(run.value.startedAt) : undefined);
    const remaining = $derived(open(definition, answers, counts, day));
    const ready = $derived(remaining.missing.length === 0 && remaining.unexplained.length === 0);
    const closed = $derived(run.value !== undefined && run.value.state !== 'InProgress');

    // the reason for a change: asked in a dialog, which answers the waiting promise with the text, or null when cancelled
    let asking = $state<{ what: string; answer: (reason: string | null) => void } | null>(null);
    let reasonOpen = $state(false);
    let reasonText = $state('');
    let reasonMissing = $state(false);

    function askReason(what: string): Promise<string | null> {
        return new Promise((resolve) => {
            reasonText = '';
            reasonMissing = false;
            asking = { what, answer: resolve };
            reasonOpen = true;
        });
    }

    function giveReason(reason: string | null): void {
        if (reason !== null && reason.trim() === '') {
            reasonMissing = true;
            return;
        }
        const waiting = asking;
        asking = null;
        reasonOpen = false;
        waiting?.answer(reason === null ? null : reason.trim());
    }

    let pending = $state<string | null>(null);
    let errors = $state<Record<string, string>>({});
    // what a split scan left for the worker, at the scan's key
    let notices = $state<Record<string, string>>({});

    // key: the answer key (pallet.3.label); false when it wasn't saved (the worker gave no reason, the server refused)
    async function save(key: string, item: Item, value: string, note: string | null): Promise<boolean> {
        if (item.kind === 'Scan' && item.split) return scanned(key, item, item.split, value, note);
        let reason: string | null = null;
        if (overwrites(item, answers.get(key), value, note)) {
            reason = await askReason(
                item.kind === 'Repeat' ? t('run.rows', { noun: capitalized(noun(item)), count: value }) : item.label,
            );
            if (reason === null) return false;
        }
        pending = key;
        const result = await answer.run({ run: id as RunId, item: key, value, note, reason });
        pending = null;
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        errors = result && !result.ok ? { ...others, [key]: t(answer.code ?? 'Unexpected') } : others;
        return result?.ok === true;
    }

    function splitMessage(error: SplitError, split: Split): string {
        switch (error.kind) {
            case 'parts':
                return t(error.rest ? 'run.scanPartsAtLeast' : 'run.scanParts', {
                    got: error.got,
                    expected: error.expected,
                    separator: split.separator ?? '',
                });
            case 'unreadable':
                return t('run.scanUnreadable', { format: t(`split.${error.format}`) });
            case 'nothing':
                return t('run.scanNothing', { tags: split.into.flatMap((p) => (p.tag ? [p.tag] : [])).join(', ') });
            case 'part':
                return t('run.scanPart', { part: error.part, label: error.label });
        }
    }

    // a code that fills other questions: the scan's own answer, then each part; one reason covers every saved answer it changes
    async function scanned(key: string, item: Item, split: Split, code: string, note: string | null): Promise<boolean> {
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        notices = Object.fromEntries(Object.entries(notices).filter(([k]) => k !== key));
        const result = splitCode(definition, key, split, code);
        if (!result.ok) {
            errors = { ...others, [key]: splitMessage(result.error, split) };
            return false;
        }
        // a deviation (out of range, a unique question's earlier answer, not the same as its pair) needs a note: the worker
        // answers it
        const twins = result.filled.filter((f) => deviatesAt(definition, answers, f.key, f.item, f.value, day));
        for (const f of result.filled)
            if (f.item.acrossRuns && !twins.includes(f) && (await elsewhereOf(f.key, f.value)) !== undefined)
                twins.push(f);
        result.left.push(...twins);
        const filled = result.filled.filter((f) => !twins.includes(f));
        const writes = [{ key, item, value: code }, ...filled].filter(
            (w) =>
                answers.get(w.key)?.value !== w.value ||
                (answers.get(w.key)?.note ?? null) !== (w.key === key ? note : null),
        );
        const changing = writes.filter((w) =>
            overwrites(w.item, answers.get(w.key), w.value, w.key === key ? note : null),
        );
        let reason: string | null = null;
        if (changing.length > 0) {
            reason = await askReason(changing.map((w) => w.item.label).join(', '));
            if (reason === null) return false;
        }
        pending = key;
        errors = others;
        for (const w of writes) {
            const saved = await answer.run({
                run: id as RunId,
                item: w.key,
                value: w.value,
                note: w.key === key ? note : null,
                reason: changing.includes(w) ? reason : null,
            });
            if (!saved?.ok) {
                errors = { ...others, [key]: `${w.item.label}: ${t(answer.code ?? 'Unexpected')}` };
                pending = null;
                return w.key !== key;
            }
        }
        pending = null;
        if (result.left.length > 0)
            notices = {
                ...notices,
                [key]: t('run.scanLeft', { questions: result.left.map((l) => l.item.label).join(', ') }),
            };
        return true;
    }

    // where an earlier instance gave a unique question's answer already: "Pallet 1"
    function twinOf(key: string, value: string): string | undefined {
        const first = duplicateOf(definition, answers, key, value);
        if (first === undefined) return undefined;
        const asked = visible.find((a) => a.key === first);
        return asked ? asked.instances.map((i) => i.label).join(' · ') : first;
    }

    // the earliest other run of the checklist that gave a unique-across-runs answer, asked of the server: "Run TO-1 (2026-12-20, Kim)"
    async function elsewhereOf(key: string, value: string): Promise<string | undefined> {
        try {
            const response = await fetch(
                `/api/runs/${encodeURIComponent(id)}/elsewhere?item=${encodeURIComponent(key)}&value=${encodeURIComponent(value)}`,
                { credentials: 'same-origin', headers: { accept: 'application/json' } },
            );
            if (!response.ok) return undefined;
            const others = (await response.json()) as { reference: string; performedBy: string; startedAt: string }[];
            const first = others[0];
            return first
                ? t('run.otherRun', { reference: first.reference, day: dayOf(first.startedAt), who: first.performedBy })
                : undefined;
        } catch {
            // offline or refused: the PDF still names the other run
            return undefined;
        }
    }

    // the other answer of a same-as pair this one differs from: "SSCC (340123450000000017)"
    function otherOf(key: string, value: string): string | undefined {
        const other = differsFrom(definition, answers, key, value);
        if (other === undefined) return undefined;
        const asked = visible.find((a) => a.key === other);
        const given = answers.get(other);
        return asked && given ? `${asked.item.label} (${shown(asked.item, given.value)})` : other;
    }

    // the labels of the questions a split fills
    function fills(split: Split | undefined): string[] {
        if (!split) return [];
        const items = new Map(allItems(definition).map((i) => [i.key, i.label]));
        return split.into.flatMap((p) => (p.key === undefined ? [] : [items.get(p.key) ?? p.key]));
    }

    // the run notes a photo through a reaction, a moment after the photo is stored: read the run again until it has
    async function settled(key: string, count: number): Promise<boolean> {
        for (let tries = 0; tries < 10; tries++) {
            await run.refresh();
            if ((photos.get(key)?.length ?? 0) === count) return true;
            await new Promise((resolve) => setTimeout(resolve, 300));
        }
        return false;
    }

    async function takePhoto(key: string, photo: Blob): Promise<void> {
        pending = key;
        const before = photos.get(key)?.length ?? 0;
        const result = await addPhoto.run({ run: id as RunId, item: key, photo });
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        if (result && !result.ok) errors = { ...others, [key]: t(addPhoto.code ?? 'Unexpected') };
        else errors = (await settled(key, before + 1)) ? others : { ...others, [key]: t('run.photoLate') };
        pending = null;
    }

    async function dropPhoto(key: string, item: Item, photo: RunPhotoId): Promise<void> {
        const reason = await askReason(item.label);
        if (reason === null) return;
        pending = key;
        const before = photos.get(key)?.length ?? 0;
        const result = await removePhoto.run({ runPhoto: photo, run: id as RunId, reason });
        if (result?.ok) await settled(key, before - 1);
        pending = null;
    }

    async function remove(key: string, item: Item): Promise<void> {
        const reason = await askReason(item.label);
        if (reason === null) return;
        pending = key;
        await clear.run({ run: id as RunId, item: key, reason });
        pending = null;
    }

    // rows the worker adds: the repeat's answer is their number
    function rowCount(asked: Asked): number {
        return Number(answers.get(asked.key)?.value ?? '0');
    }

    function noun(item: Item): string {
        return item.repeat?.noun ?? item.label;
    }

    function capitalized(text: string): string {
        return text.charAt(0).toUpperCase() + text.slice(1);
    }

    async function finish(): Promise<void> {
        const result = await complete.run({ run: id as RunId });
        if (result?.ok) scrollTo({ top: 0 });
    }

    function goTo(asked: Asked): void {
        const element = document.getElementById(`item-${asked.key}`);
        element?.scrollIntoView({ behavior: 'smooth', block: 'center' });
        element?.querySelector<HTMLElement>('button, input, textarea')?.focus({ preventScroll: true });
    }

    const total = $derived(visible.length);
</script>

<Dialog
    bind:open={reasonOpen}
    title={t('run.reasonTitle')}
    onclose={() => {
        // Escape or the backdrop: cancelled
        if (asking) giveReason(null);
    }}
>
    <p class="intro">{t('run.reasonIntro', { what: asking?.what ?? '' })}</p>
    <TextField
        label={t('run.reason')}
        multiline
        required
        bind:value={reasonText}
        error={reasonMissing ? t('run.reasonMissing') : undefined}
    />
    {#snippet footer()}
        <Button
            onclick={() => {
                giveReason(null);
            }}
        >
            {t('run.reasonCancel')}
        </Button>
        <Button
            variant="primary"
            onclick={() => {
                giveReason(reasonText);
            }}
        >
            {t('run.reasonSave')}
        </Button>
    {/snippet}
</Dialog>

{#if run.value}
    {@const r = run.value}
    <section class="runner">
        <header class="head">
            <h1>{r.title}</h1>
            <p class="meta">
                <strong>{r.reference}</strong> · {r.performedBy}{r.customer ? ` · ${r.customer}` : ''}
            </p>
            {#if !closed}
                <div
                    class="progress"
                    role="progressbar"
                    aria-label={t('run.progressLabel')}
                    aria-valuemin={0}
                    aria-valuemax={total}
                    aria-valuenow={answeredCount}
                >
                    <div class="bar" style:width={`${total === 0 ? 0 : (answeredCount / total) * 100}%`}></div>
                </div>
                <p class="meta">{t('run.progress', { answered: answeredCount, total })}</p>
            {/if}
        </header>

        {#if r.state === 'Completed'}
            <div class="banner done" role="status">
                <p>{t('run.completed')}</p>
                <div class="actions">
                    <RunPdfLink class="button primary" run={id as RunId} label={t('run.pdf')} />
                    <RunPdfLink class="button" run={id as RunId} trail label={t('run.pdfChanges')} />
                    <a class="button" href="#/start">{t('run.another')}</a>
                </div>
            </div>
        {:else if r.state === 'Cancelled'}
            <div class="banner cancelled" role="status"><p>{t('run.cancelled')} {r.cancelReason ?? ''}</p></div>
        {/if}

        {#if closed}
            <ChecklistView {definition} answers={r.answers} photos={r.photos} />
            <TrailView {definition} trail={r.trail} />
        {:else}
            {#each definition.sections as section, index (index)}
                {@const asked = showingIn(definition, section, answers)}
                {#if asked.length > 0}
                    <section class="section">
                        {#if section.title}<h2>{section.title}</h2>{/if}
                        {#if section.text}<p class="intro">{section.text}</p>{/if}
                        <ul class="items">
                            {#each rows(asked) as row (row.id)}
                                {#if row.kind === 'heading'}
                                    <li class="instance" style:--depth={row.depth} class:inner={row.depth > 0}>
                                        <h3>{row.instance.label}</h3>
                                    </li>
                                {:else if row.asked.item.kind === 'Repeat' && answered(row.asked.item)}
                                    {@const count = rowCount(row.asked)}
                                    <li class="rows" style:--depth={row.asked.depth} class:inner={row.asked.depth > 0}>
                                        <span id={`item-${row.asked.key}`}>
                                            {t('run.rows', { noun: capitalized(noun(row.asked.item)), count })}
                                        </span>
                                        <Button
                                            disabled={pending !== null || count >= maxInstances}
                                            onclick={() =>
                                                void save(row.asked.key, row.asked.item, String(count + 1), null)}
                                        >
                                            {t('run.addRow', { noun: noun(row.asked.item) })}
                                        </Button>
                                        {#if count > 0}
                                            <button
                                                type="button"
                                                class="link"
                                                disabled={pending !== null}
                                                onclick={() =>
                                                    void save(row.asked.key, row.asked.item, String(count - 1), null)}
                                            >
                                                {t('run.removeRow', { noun: noun(row.asked.item) })}
                                            </button>
                                        {/if}
                                    </li>
                                {:else if row.asked.item.kind === 'Photo'}
                                    {@const key = row.asked.key}
                                    <li style:--depth={row.asked.depth} class:inner={row.asked.depth > 0}>
                                        <PhotoCard
                                            item={row.asked.item}
                                            answerKey={key}
                                            photos={photos.get(key) ?? []}
                                            disabled={pending !== null}
                                            pending={pending === key}
                                            error={errors[key]}
                                            onadd={(photo: Blob) => takePhoto(key, photo)}
                                            onremove={(photo: RunPhotoId) => void dropPhoto(key, row.asked.item, photo)}
                                        />
                                    </li>
                                {:else if answered(row.asked.item)}
                                    {@const key = row.asked.key}
                                    <li style:--depth={row.asked.depth} class:inner={row.asked.depth > 0}>
                                        <ItemCard
                                            item={row.asked.item}
                                            answerKey={key}
                                            answer={answers.get(key)}
                                            disabled={pending !== null}
                                            pending={pending === key}
                                            error={errors[key]}
                                            notice={notices[key]}
                                            fills={fills(row.asked.item.split)}
                                            duplicate={row.asked.item.unique
                                                ? (value: string) => twinOf(key, value)
                                                : undefined}
                                            differs={(value: string) => otherOf(key, value)}
                                            elsewhere={row.asked.item.acrossRuns
                                                ? (value: string) => elsewhereOf(key, value)
                                                : undefined}
                                            {day}
                                            onanswer={(value: string, note: string | null) =>
                                                save(key, row.asked.item, value, note)}
                                            onclear={() => void remove(key, row.asked.item)}
                                        />
                                    </li>
                                {/if}
                            {/each}
                        </ul>
                    </section>
                {/if}
            {/each}
        {/if}

        {#if !closed}
            <footer class="finish">
                {#if remaining.missing.length > 0}
                    <p>
                        {t('run.missing', { count: remaining.missing.length })}
                        <button
                            type="button"
                            class="link"
                            onclick={() => {
                                const first = remaining.missing[0];
                                if (first) goTo(first);
                            }}
                        >
                            {t('run.goTo')}
                        </button>
                    </p>
                {/if}
                {#if remaining.unexplained.length > 0}
                    <p>
                        {t('run.unexplained', { count: remaining.unexplained.length })}
                        <button
                            type="button"
                            class="link"
                            onclick={() => {
                                const first = remaining.unexplained[0];
                                if (first) goTo(first);
                            }}
                        >
                            {t('run.goTo')}
                        </button>
                    </p>
                {/if}
                {#if complete.code}<p class="error" role="alert">{t(complete.code)}</p>{/if}
                <Button variant="primary" disabled={!ready} loading={complete.pending} onclick={() => void finish()}>
                    {t('run.complete')}
                </Button>
            </footer>
        {/if}
    </section>
{:else if run.violation}
    <p role="alert">{t(run.violation.kind === 'error' ? run.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .runner {
        max-width: 42rem;
        margin: 0 auto;
        display: flex;
        flex-direction: column;
        gap: 1rem;
        padding-bottom: 2rem;
    }
    .head {
        position: sticky;
        top: 0;
        z-index: 1;
        background: var(--t-color-bg, #fff);
        padding: 0.25rem 0 0.5rem;
        border-bottom: 1px solid var(--t-color-border, #d0d4da);
    }
    h1 {
        font-size: 1.3rem;
        margin: 0 0 0.25rem;
    }
    h2 {
        font-size: 1.15rem;
        margin: 0.5rem 0;
    }
    .meta,
    .intro {
        margin: 0.25rem 0;
        color: var(--t-color-text-muted, #5f6368);
    }
    .progress {
        height: 6px;
        background: #e3e6ea;
        border-radius: 3px;
        overflow: hidden;
        margin-top: 0.5rem;
    }
    .bar {
        height: 100%;
        background: #2e7d32;
        transition: width 0.2s;
    }
    .items {
        margin: 0;
        padding: 0;
        display: flex;
        flex-direction: column;
        gap: 0.6rem;
    }
    .items > li {
        list-style: none;
        margin-left: calc(var(--depth, 0) * 0.9rem);
    }
    /* below a question that shows it, or in an instance */
    .items > li.inner {
        padding-left: 0.6rem;
        border-left: 3px dashed var(--t-color-border, #c4c9d0);
    }
    .instance h3 {
        font-size: 1rem;
        margin: 0.4rem 0 0;
    }
    .rows {
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        gap: 0.5rem;
        padding: 0.5rem 0;
        font-weight: 600;
    }
    .banner {
        border-radius: 8px;
        padding: 0.75rem 1rem;
    }
    .banner p {
        margin: 0 0 0.5rem;
        font-weight: 600;
    }
    .done {
        background: #e8f5e9;
        border: 1px solid #2e7d32;
    }
    .cancelled {
        background: #f5f5f5;
        border: 1px solid #9e9e9e;
    }
    .actions {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
    }
    /* :global: the PDF links are RunPdfLink's anchors */
    .actions :global(.button) {
        display: inline-flex;
        align-items: center;
        min-height: 44px;
        padding: 0 1rem;
        border-radius: 8px;
        border: 2px solid var(--t-color-accent, #b4500a);
        color: var(--t-color-accent, #b4500a);
        text-decoration: none;
        font-weight: 600;
    }
    .actions :global(.button.primary) {
        background: var(--t-color-accent, #b4500a);
        color: #fff;
    }
    .finish {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        padding: 1rem;
        border: 1px solid var(--t-color-border, #d0d4da);
        border-radius: 8px;
        background: #fafafa;
    }
    .finish p {
        margin: 0;
    }
    .error {
        color: #b71c1c;
    }
    .link {
        background: none;
        border: 0;
        padding: 0 0.25rem;
        color: var(--t-color-accent, #b4500a);
        text-decoration: underline;
        font: inherit;
        cursor: pointer;
    }
</style>
