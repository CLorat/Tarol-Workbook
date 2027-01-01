<!--
  @component
  A checklist being filled in, made for a phone: the sections and their questions one below the other, each answer saved as
  it is given (the server keeps it, so a closed browser loses nothing), what is still open at the bottom, and Complete once
  nothing is. Without a network an answer, a clearing or a photo is kept on the phone and sent when the network is back
  (W-35): it shows as given, marked as waiting; what the server then refuses shows at its question. Questions an answer shows appear indented below it; a repeat's questions come once per instance, below a
  heading ("Pallet 2"); for rows the worker adds, buttons add and remove one. Changing or clearing a saved answer, taking a
  row away and removing a photo ask for a reason first (decision W-19). Complete first shows the report (the summary, then
  every answer) and only its own button completes the run (W-44). A completed run shows its answers, the PDF (also
  with the changes) and the audit trail.
-->
<script lang="ts">
    import { tick } from 'svelte';
    import { Button, Dialog, getMessages, Spinner, TextField } from '@clorat/tarol-design';
    import type { OutboxEntry } from '@clorat/tarol-client/outbox';
    import { action, getTarol, query } from '@clorat/tarol-svelte';
    import type { ChangeRequest } from '@clorat/tarol-client';
    import { requests, type RunDetails, type RunId, type RunPhotoId } from './api';
    import ChecklistView from './ChecklistView.svelte';
    import KnownValues from './KnownValues.svelte';
    import ItemCard from './ItemCard.svelte';
    import { codeOf, keptOf, keptPhotos, withKept, type Kept, type KeptKind } from './offline';
    import { getOffline } from './offline.svelte';
    import PhotoCard from './PhotoCard.svelte';
    import RunPdfLink from './RunPdfLink.svelte';
    import RunSummary from './RunSummary.svelte';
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
        changedOn,
        splitCode,
        type Split,
        type SplitError,
        type Asked,
        type Given,
        type Item,
    } from './checklist';

    const {
        id,
        onsignin,
    }: {
        id: string;
        /** Signs in again, back to this page (Entra ID, W-42); without it the page can only ask for a reload. */
        onsignin?: (() => void) | undefined;
    } = $props();
    const { client } = getTarol();
    const t = getMessages();

    const run = query<RunDetails>(() => requests.runDetails({ run: id as RunId }));
    // answers, clearings and photos go through the outbox, so a lost network loses none; completing and removing a photo
    // need the server's answer at once
    const offline = getOffline();
    const complete = action(requests.completeRun);
    const removePhoto = action(requests.removePhoto);

    const definition = $derived(run.value ? parseDefinition(run.value.definition) : { sections: [] });
    // answers the server took since the run was last read: they stay in view until it is read again
    let held = $state.raw<readonly OutboxEntry[]>([]);
    // what the phone holds for this run, in the order it was given
    const kept = $derived(keptOf(id, offline.entries, held));
    const waiting = $derived(kept.filter((k) => k.state === 'waiting'));
    const refused = $derived(kept.filter((k) => k.state === 'refused'));
    // the answers as the worker gave them: the server's, then what waits (a refused one is none)
    const answers = $derived(
        withKept(
            new Map<string, Given>((run.value?.answers ?? []).map((a) => [a.item, { value: a.value, note: a.note }])),
            kept,
        ),
    );
    // the questions that show (a condition or a repeat can add some): groups and repeats are no questions
    const visible = $derived(
        showing(definition, answers).filter((a) => a.item.kind !== 'Group' && a.item.kind !== 'Repeat'),
    );
    // the photos of each answer key, oldest first
    const photos = $derived(photosByKey(run.value?.photos ?? []));
    // with the photos that wait: the server will count them
    const waitingPhotos = $derived(keptPhotos(kept));
    const counts = $derived(
        new Map(
            [...new Set([...photos.keys(), ...waitingPhotos.keys()])].map((key) => [
                key,
                (photos.get(key)?.length ?? 0) + (waitingPhotos.get(key) ?? 0),
            ]),
        ),
    );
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
        const problem = await give(
            key,
            requests.answerItem({ run: id as RunId, item: key, value, note, reason }),
            'outbox.answer',
        );
        pending = null;
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        errors = problem === null ? others : { ...others, [key]: problem };
        return problem === null;
    }

    // Gives a change to the outbox: null when the server took it or the phone keeps it for later, else what to show at the
    // question (the server's refusal; or the phone couldn't store it). An earlier refusal at the question is given up for it.
    async function give(key: string, request: ChangeRequest<unknown>, label: KeptKind): Promise<string | null> {
        try {
            for (const k of refused) if (k.item === key) await offline.discard(k.key);
            const sent = await offline.send(request, label);
            return sent.state === 'refused' ? t(codeOf(sent.failed.violation)) : null;
        } catch {
            return t('Unexpected');
        }
    }

    // the server took answers that waited: they stay in view until the run is read with them
    async function confirm(sent: readonly OutboxEntry[]): Promise<void> {
        await run.refresh();
        // no network again: tried when it is back
        if (run.violation === undefined) held = held.filter((e) => !sent.includes(e));
    }

    // the run notes a photo through a reaction, a moment after the photo is stored: read the run again until it has
    async function arrive(count: number): Promise<boolean> {
        const expected = (run.value?.photos.length ?? 0) + count;
        for (let tries = 0; tries < 10; tries++) {
            await run.refresh();
            if ((run.value?.photos.length ?? 0) >= expected) return true;
            await new Promise((resolve) => setTimeout(resolve, 300));
        }
        return false;
    }
    let arriving = Promise.resolve(true);

    $effect(() => {
        const off = offline.onSent((sent) => {
            const mine = keptOf(id, sent);
            const photosSent = mine.filter((k) => k.kind === 'outbox.photo').length;
            if (photosSent > 0) arriving = arrive(photosSent);
            const others = sent.filter((e) => mine.some((k) => k.key === e.key && k.kind !== 'outbox.photo'));
            if (others.length === 0) return;
            held = [...held, ...others];
            void confirm(others);
        });
        const again = (): void => {
            if (held.length > 0) void confirm(held);
        };
        addEventListener('online', again);
        return () => {
            off();
            removeEventListener('online', again);
        };
    });

    // what the server said to a change it refused after the network was back
    function refusal(k: Kept, item: Item | undefined): string {
        const why = t(k.violation ? codeOf(k.violation) : 'Unexpected');
        return k.kind === 'outbox.photo'
            ? t('run.refusedPhoto', { why })
            : k.kind === 'outbox.clear'
              ? t('run.refusedClear', { why })
              : t('run.refused', { value: item ? shown(item, k.value ?? '') : (k.value ?? ''), why });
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
            const problem = await give(
                w.key,
                requests.answerItem({
                    run: id as RunId,
                    item: w.key,
                    value: w.value,
                    note: w.key === key ? note : null,
                    reason: changing.includes(w) ? reason : null,
                }),
                'outbox.answer',
            );
            if (problem !== null) {
                errors = { ...others, [key]: `${w.item.label}: ${problem}` };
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
            // through the client, which sends the sign-in's token (W-42)
            const others = await client.read<{ reference: string; performedBy: string; startedAt: string }[]>(
                `/api/runs/${encodeURIComponent(id)}/elsewhere?item=${encodeURIComponent(key)}&value=${encodeURIComponent(value)}`,
            );
            if (!others.ok) return undefined;
            const first = others.value[0];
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
    function updateOf(item: string): string | undefined {
        const asset = definition.asset;
        const field = asset?.updates?.find((u) => u.item === item);
        return asset && field ? t('run.updates', { type: asset.type, field: field.label }) : undefined;
    }

    function fills(split: Split | undefined): string[] {
        if (!split) return [];
        const items = new Map(allItems(definition).map((i) => [i.key, i.label]));
        return split.into.flatMap((p) => (p.key === undefined ? [] : [items.get(p.key) ?? p.key]));
    }

    // a photo was removed: read the run again until it shows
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
        const problem = await give(key, requests.addPhoto({ run: id as RunId, item: key, photo }), 'outbox.photo');
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        if (problem !== null) errors = { ...others, [key]: problem };
        // sent: the run shows it a moment later; kept for later: it shows as waiting
        else if ((waitingPhotos.get(key) ?? 0) > 0 || (photos.get(key)?.length ?? 0) > before) errors = others;
        else errors = (await arriving) ? others : { ...others, [key]: t('run.photoLate') };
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
        const problem = await give(key, requests.clearAnswer({ run: id as RunId, item: key, reason }), 'outbox.clear');
        pending = null;
        const others = Object.fromEntries(Object.entries(errors).filter(([k]) => k !== key));
        errors = problem === null ? others : { ...others, [key]: problem };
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

    // the report is read before the run is completed: Complete opens it, its own button completes
    let reviewing = $state(false);
    let reviewTitle = $state<HTMLElement>();

    async function review(open: boolean): Promise<void> {
        reviewing = open;
        await tick();
        scrollTo({ top: 0 });
        // the page changed under the button: say where the worker is now
        reviewTitle?.focus({ preventScroll: true });
    }

    async function finish(): Promise<void> {
        const result = await complete.run({ run: id as RunId });
        if (result?.ok) scrollTo({ top: 0 });
    }

    async function goTo(asked: { readonly key: string }): Promise<void> {
        if (reviewing) {
            reviewing = false;
            await tick();
        }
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

<!-- what the phone holds for a question: that it waits to be sent, and what the server refused -->
{#snippet keptAt(key: string, item: Item)}
    {@const here = kept.filter((k) => k.item === key)}
    {@const photosHere = here.filter((k) => k.kind === 'outbox.photo' && k.state === 'waiting').length}
    {#if photosHere > 0}
        <p class="kept" role="status">{t('run.photosWaiting', { count: photosHere })}</p>
    {:else if here.some((k) => k.state === 'waiting')}
        <p class="kept" role="status">{t('run.waitingHere')}</p>
    {/if}
    {#each here.filter((k) => k.state === 'refused') as k (k.key)}
        <p class="error refusal" role="alert">
            {refusal(k, item)}
            <button type="button" class="link" onclick={() => void offline.discard(k.key)}>{t('run.discard')}</button>
        </p>
    {/each}
{/snippet}

{#if run.value}
    {@const r = run.value}
    <section class="runner">
        <header class="head">
            {#if r.test}<p class="test">{t('run.testNotice')}</p>{/if}
            <h1>{r.title}</h1>
            <p class="meta">
                <strong>{r.reference}</strong>{r.assetNumber ? ` · ${r.assetNumber}` : ''} · {r.performedBy}{r.customer
                    ? ` · ${r.customer}`
                    : ''}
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
                {#if waiting.length > 0 || refused.length > 0 || offline.needsSignIn || !offline.online}
                    <div class="outbox" role="status" class:offline={!offline.online}>
                        {#if !offline.online}<p>{t('run.offline')}</p>{/if}
                        {#if waiting.length > 0}
                            <p>
                                {t('run.waiting', { count: waiting.length })}
                                {#if offline.online && !offline.syncing && !offline.needsSignIn}
                                    <button type="button" class="link" onclick={() => void offline.flush()}>
                                        {t('run.sendNow')}
                                    </button>
                                {/if}
                            </p>
                        {/if}
                        {#if offline.needsSignIn}
                            <p class="error">
                                {#if onsignin}
                                    {t('run.signInAgain')}
                                    <button type="button" class="link" onclick={onsignin}>{t('signin.again')}</button>
                                {:else}{t('run.signIn')}{/if}
                            </p>
                        {/if}
                        {#if refused.length > 0}
                            <p class="error">
                                {t('run.refusedCount', { count: refused.length })}
                                <button
                                    type="button"
                                    class="link"
                                    onclick={() => {
                                        const first = refused[0];
                                        if (first) void goTo({ key: first.item });
                                    }}
                                >
                                    {t('run.goTo')}
                                </button>
                            </p>
                        {/if}
                    </div>
                {/if}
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

        {#if closed && refused.length > 0}
            <!-- closed meanwhile (completed or cancelled elsewhere): what the phone still held is named, as no question shows it -->
            <div class="outbox" role="alert">
                {#each refused as k (k.key)}
                    {@const item = allItems(definition).find((i) => k.item === i.key || k.item.endsWith(`.${i.key}`))}
                    <p class="error">
                        {item?.label ?? k.item}: {refusal(k, item)}
                        <button type="button" class="link" onclick={() => void offline.discard(k.key)}>
                            {t('run.discard')}
                        </button>
                    </p>
                {/each}
            </div>
        {/if}
        {#if definition.asset && r.assetNumber}
            {@const which = { type: definition.asset.type, number: r.assetNumber }}
            <KnownValues
                title={t(closed ? 'run.knownThen' : 'run.known', which)}
                values={definition.asset.known ?? []}
            />
            {#if r.assetValues.length > 0}
                <KnownValues title={t('run.changed', which)} values={changedOn(definition.asset, r.assetValues)} />
            {/if}
        {/if}
        {#if closed}
            {#if definition.summary}<RunSummary run={id as RunId} />{/if}
            <ChecklistView {definition} answers={r.answers} photos={r.photos} />
            <TrailView {definition} trail={r.trail} />
        {:else if reviewing}
            <h2 class="review" tabindex="-1" bind:this={reviewTitle}>{t('run.review')}</h2>
            {#if definition.summary}<RunSummary run={id as RunId} />{/if}
            <ChecklistView {definition} answers={r.answers} photos={r.photos} />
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
                                        {@render keptAt(row.asked.key, row.asked.item)}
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
                                        {@render keptAt(key, row.asked.item)}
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
                                            updates={updateOf(row.asked.item.key)}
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
                                        {@render keptAt(key, row.asked.item)}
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
                                if (first) void goTo(first);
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
                                if (first) void goTo(first);
                            }}
                        >
                            {t('run.goTo')}
                        </button>
                    </p>
                {/if}
                {#if waiting.length > 0}
                    <p>{t('run.sendFirst')}</p>
                {:else if refused.length > 0}
                    <p>{t('run.refusedFirst')}</p>
                {/if}
                {#if complete.code}<p class="error" role="alert">{t(complete.code)}</p>{/if}
                <Button
                    variant="primary"
                    disabled={!ready || waiting.length > 0 || refused.length > 0}
                    loading={complete.pending}
                    onclick={() => void (reviewing ? finish() : review(true))}
                >
                    {t(reviewing ? 'run.completeNow' : 'run.complete')}
                </Button>
                {#if reviewing}
                    <Button variant="secondary" disabled={complete.pending} onclick={() => void review(false)}>
                        {t('run.back')}
                    </Button>
                {/if}
            </footer>
        {/if}
    </section>
{:else if run.violation}
    <p role="alert">{t(run.violation.kind === 'error' ? run.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .test {
        margin: 0 0 0.25rem;
        padding: 0.25rem 0.5rem;
        border-radius: 4px;
        background: var(--wb-test);
        color: var(--wb-test-fg);
        font-weight: 700;
    }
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
        background: var(--wb-ground);
        padding: 0.25rem 0 0.5rem;
        border-bottom: 1px solid var(--t-color-border);
    }
    /* on a phone the shell's header (3.5rem, AppShell) stays at the top: the run's head sticks below it */
    @media (max-width: 40rem) {
        .head {
            top: 3.5rem;
        }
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
        color: var(--t-color-fg-muted);
    }
    .progress {
        height: 6px;
        background: var(--t-color-bg-muted);
        border-radius: 3px;
        overflow: hidden;
        margin-top: 0.5rem;
    }
    .bar {
        height: 100%;
        background: var(--t-color-success);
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
        border-left: 3px dashed var(--t-color-border);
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
        background: var(--wb-success-tint);
        border: 1px solid var(--t-color-success);
    }
    .cancelled {
        background: var(--t-color-bg-muted);
        border: 1px solid var(--t-color-border-strong);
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
        border: 2px solid var(--t-color-accent);
        color: var(--t-color-accent);
        text-decoration: none;
        font-weight: 600;
    }
    .actions :global(.button.primary) {
        background: var(--t-color-accent);
        color: var(--t-color-accent-fg);
    }
    .finish {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        padding: 1rem;
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
        background: var(--t-color-bg);
    }
    .finish p {
        margin: 0;
    }
    .review {
        margin: 0;
        font-size: 1.15rem;
    }
    .error {
        color: var(--t-color-danger);
    }
    .outbox {
        margin-top: 0.4rem;
        padding: 0.4rem 0.6rem;
        border-radius: 6px;
        border: 1px solid var(--t-color-warning);
        background: var(--wb-warning-tint);
        font-size: 0.9rem;
    }
    .outbox p,
    .kept,
    .refusal {
        margin: 0.15rem 0;
    }
    .kept {
        font-size: 0.85rem;
        font-weight: 400;
        color: var(--t-color-warning);
    }
    .kept::before {
        content: '↻ ';
    }
    .link {
        background: none;
        border: 0;
        padding: 0 0.25rem;
        color: var(--t-color-accent);
        text-decoration: underline;
        font: inherit;
        cursor: pointer;
    }
</style>
