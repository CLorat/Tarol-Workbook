// The worker's answers on a phone that loses its network (decision W-35): each answer goes through tarol-client's outbox,
// which stores it on the phone before it is sent and sends it again, in order and with the same idempotency key, until the
// server answered. This file is what the runner needs around it, without Svelte: which stored changes belong to a run, the
// answers as the worker gave them (the server's, then what waits), and one send that doesn't keep the worker waiting.
import type { ChangeRequest, Failed, Violation } from '@clorat/tarol-client';
import type { Outbox, OutboxEntry } from '@clorat/tarol-client/outbox';
import { requests, type RunId } from './api';
import type { Given } from './checklist';

/** What a stored change is, as its outbox label (a message id). */
export type KeptKind = 'outbox.answer' | 'outbox.clear' | 'outbox.photo';

/**
 * A change of a run that the phone holds: `waiting` to be sent, `sent` but not yet in the run as the phone last read it, or
 * `refused` by the server (kept until the worker answers again or discards it).
 */
export interface Kept {
    /** The outbox entry's key. */
    readonly key: string;
    readonly kind: KeptKind;
    /** The answer key (`pallet.3.label`). */
    readonly item: string;
    /** An answer's value. */
    readonly value?: string;
    /** An answer's note. */
    readonly note?: string | null;
    readonly state: 'waiting' | 'sent' | 'refused';
    /** The server's refusal. */
    readonly violation?: Violation;
}

const text = (body: unknown, member: string): string | undefined => {
    const value = (body as Readonly<Record<string, unknown>> | null | undefined)?.[member];
    return typeof value === 'string' ? value : undefined;
};

/**
 * The changes of one run among the outbox's entries, in the order they were given: first the ones `sent` since the run was
 * last read (`held`), then the outbox's own.
 */
export function keptOf(
    run: string,
    entries: readonly OutboxEntry[],
    held: readonly OutboxEntry[] = [],
): readonly Kept[] {
    const id = run as RunId;
    const answer = requests.answerItem({ run: id, item: '', value: '', note: null, reason: null }).path;
    const clear = requests.clearAnswer({ run: id, item: '', reason: null }).path;
    const photo = requests.addPhoto({ run: id, item: '', photo: new Blob() }).path;
    const of = (entry: OutboxEntry, sent: boolean): Kept[] => {
        const { path, body } = entry.request;
        const kind: KeptKind | undefined =
            path === answer
                ? 'outbox.answer'
                : path === clear
                  ? 'outbox.clear'
                  : path === photo && text(body, 'run') === run
                    ? 'outbox.photo'
                    : undefined;
        const item = text(body, 'item');
        if (kind === undefined || item === undefined) return [];
        const value = text(body, 'value');
        return [
            {
                key: entry.key,
                kind,
                item,
                ...(kind === 'outbox.answer' && value !== undefined ? { value, note: text(body, 'note') ?? null } : {}),
                state: sent ? 'sent' : entry.state === 'failed' ? 'refused' : 'waiting',
                ...(entry.violation === undefined ? {} : { violation: entry.violation }),
            },
        ];
    };
    return [...held.flatMap((e) => of(e, true)), ...entries.flatMap((e) => of(e, false))];
}

/**
 * The answers as the worker gave them: the server's, then every kept answer and clearing in order. A refused one is left
 * out: the server decides, so it is no answer.
 */
export function withKept(answers: ReadonlyMap<string, Given>, kept: readonly Kept[]): Map<string, Given> {
    const all = new Map(answers);
    for (const k of kept) {
        if (k.state === 'refused') continue;
        if (k.kind === 'outbox.answer' && k.value !== undefined)
            all.set(k.item, { value: k.value, note: k.note ?? null });
        else if (k.kind === 'outbox.clear') all.delete(k.item);
    }
    return all;
}

/** How many kept photos each answer key has that the run doesn't show yet. */
export function keptPhotos(kept: readonly Kept[]): Map<string, number> {
    const counts = new Map<string, number>();
    for (const k of kept)
        if (k.kind === 'outbox.photo' && k.state !== 'refused') counts.set(k.item, (counts.get(k.item) ?? 0) + 1);
    return counts;
}

/**
 * The entries that left the outbox because the server took them: in `before`, no longer in `after`, and not dropped on
 * purpose (`discarded`). The outbox itself doesn't say why an entry is gone (WS-32).
 */
export function leftAsSent(
    before: readonly OutboxEntry[],
    after: readonly OutboxEntry[],
    discarded: ReadonlySet<string>,
): OutboxEntry[] {
    const still = new Set(after.map((e) => e.key));
    return before.filter((e) => !still.has(e.key) && !discarded.has(e.key));
}

/** Tells when the server took entries: the outbox's `subscribe` only says that something changed (WS-32). */
export interface Departures {
    /** An entry that is about to be discarded on purpose: its leaving is no "sent". */
    readonly discarding: (key: string) => void;
    /** Called with the entries the server took, when they leave the outbox. Returns the unsubscribe. */
    readonly onSent: (listener: (sent: readonly OutboxEntry[]) => void) => () => void;
}

/** Watches an outbox for the entries the server took (see {@link leftAsSent}). */
export function departures(outbox: Outbox): Departures {
    const discarded = new Set<string>();
    const listeners = new Set<(sent: readonly OutboxEntry[]) => void>();
    let before = outbox.entries;
    outbox.subscribe(() => {
        const sent = leftAsSent(before, outbox.entries, discarded);
        before = outbox.entries;
        if (sent.length > 0) for (const listener of listeners) listener(sent);
    });
    return {
        discarding: (key) => {
            discarded.add(key);
        },
        onSent: (listener) => {
            listeners.add(listener);
            return () => listeners.delete(listener);
        },
    };
}

/** The message id of a refusal: its code, or the first code of its first field. */
export function codeOf(violation: Violation): string {
    return violation.kind === 'error' ? violation.code : (Object.values(violation.errors)[0]?.[0] ?? 'Unexpected');
}

/** How a send ended for the worker: the server has it, the phone keeps it for later, or the server refused it. */
export type Sent =
    { readonly state: 'sent' } | { readonly state: 'kept' } | { readonly state: 'refused'; readonly failed: Failed };

/** Settings of {@link send}. */
export interface SendOptions {
    /** How long the worker waits for the first attempt (ms) before the answer counts as kept. Default 4 s. */
    readonly patience?: number;
    /** Whether the phone is online. Default `navigator.onLine`. */
    readonly online?: () => boolean;
    /** Called with the stored entry's key before it is discarded (a refusal the worker sees at once). */
    readonly discarding?: (key: string) => void;
}

const failedOf = (entry: OutboxEntry): Failed => ({
    ok: false,
    violation: entry.violation ?? { kind: 'error', code: 'Unexpected' },
    status: entry.status ?? 0,
    ...(entry.requestId === undefined ? {} : { requestId: entry.requestId }),
});

/**
 * Sends a change through the outbox and says how it ended for the worker.
 *
 * - The server took it: `sent`.
 * - No network, a server error, or no answer within `patience`: `kept`. The change is stored and the outbox sends it later;
 *   a refusal then stays in the outbox as a `failed` entry for the runner to show.
 * - The server refused it while the worker waits: `refused`, and the entry is discarded, as the worker sees the refusal at
 *   the question and answers again.
 *
 * It throws what `outbox.submit` throws (no signed-in scope, a store that can't write): then nothing is kept.
 */
export async function send<T>(
    outbox: Outbox,
    request: ChangeRequest<T>,
    label: KeptKind,
    options: SendOptions = {},
): Promise<Sent> {
    const online = options.online ?? (() => (navigator.onLine as boolean | undefined) !== false);
    // the outbox keeps the request object in its entry, which is how the entry is found again: submit doesn't return its key (WS-32)
    const stored = (): OutboxEntry | undefined => outbox.entries.find((e) => e.request === request);
    // false once the worker was told "kept": a refusal found after that stays in the outbox for the runner to show
    let watched = true;
    const outcome = async (): Promise<Sent> => {
        const first = await outbox.submit(request, { label });
        if (first.state === 'sent') return { state: 'sent' };
        // stored while an earlier send was running: that send doesn't take it, and nothing sends it afterwards (WS-32)
        if (first.state === 'queued' && first.result === undefined && online()) await outbox.flush();
        const entry = stored();
        if (entry === undefined) return { state: 'sent' };
        if (entry.state !== 'failed' || !watched) return { state: 'kept' };
        options.discarding?.(entry.key);
        await outbox.discard(entry.key);
        return { state: 'refused', failed: first.state === 'failed' ? first.result : failedOf(entry) };
    };
    const attempt = outcome();
    let timer: ReturnType<typeof setTimeout> | undefined;
    const slow = new Promise<'slow'>((resolve) => {
        timer = setTimeout(() => {
            resolve('slow');
        }, options.patience ?? 4_000);
    });
    try {
        const first = await Promise.race([attempt, slow]);
        if (first !== 'slow') return first;
        // not stored yet (a slow store): then the worker waits after all, as nothing holds the answer
        if (stored() === undefined) return await attempt;
        // the attempt goes on; what it ends with shows through the outbox's entries
        watched = false;
        attempt.catch(() => undefined);
        return { state: 'kept' };
    } finally {
        clearTimeout(timer);
    }
}
