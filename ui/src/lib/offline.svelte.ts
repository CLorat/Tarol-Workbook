// The outbox as Svelte state (W-35). tarol-svelte has no binding for tarol-client's outbox (WS-31), so this is the small
// one the runner needs, over `outbox.subscribe`: the entries, whether the phone is online, and a send that says how it ended.
import type { ChangeRequest, TarolClient } from '@clorat/tarol-client';
import { idbStore } from '@clorat/tarol-client/idb';
import { createOutbox, memoryStore, type OutboxEntry } from '@clorat/tarol-client/outbox';
import { getContext, setContext } from 'svelte';
import { departures, send, type KeptKind, type Sent } from './offline';

/** The phone's outbox for a page: what it holds, and how to give it a change. */
export interface Offline {
    /** The outbox's entries (every run's), oldest first. */
    readonly entries: readonly OutboxEntry[];
    /** Whether the browser says it has a network. */
    readonly online: boolean;
    /** A send is running. */
    readonly syncing: boolean;
    /** The server asked for a sign-in: nothing is sent until the page signed in again. */
    readonly needsSignIn: boolean;
    /** Stores the change, sends it, and says how that ended for the worker (see `send` in offline.ts). */
    send<T>(request: ChangeRequest<T>, label: KeptKind): Promise<Sent>;
    /** Drops an entry on purpose (a refused answer the worker gives up). */
    discard(key: string): Promise<void>;
    /** Tries to send what waits, now. */
    flush(): Promise<void>;
    /** Reads the stored entries of the person who is signed in now, and sends what waits. */
    load(): Promise<void>;
    /** Called with the entries the server took, when they leave the outbox. Returns the unsubscribe. */
    onSent(listener: (sent: readonly OutboxEntry[]) => void): () => void;
}

/**
 * Creates the page's outbox on IndexedDB (in memory where a browser has none: then a closed tab loses what waits).
 * `scope` is `<tenant>/<person>` of who is signed in, or `null` before that is known.
 */
export function createOffline(client: TarolClient, scope: () => string | null): Offline {
    const outbox = createOutbox({
        client,
        store: typeof indexedDB === 'undefined' ? memoryStore() : idbStore('workbook-offline'),
        scope,
    });
    let entries = $state.raw<readonly OutboxEntry[]>(outbox.entries);
    let syncing = $state(false);
    let needsSignIn = $state(false);
    let online = $state(navigator.onLine);
    const left = departures(outbox);

    // for the page's whole life: the app creates one
    outbox.subscribe(() => {
        entries = outbox.entries;
        syncing = outbox.syncing;
        needsSignIn = outbox.needsSignIn;
    });
    addEventListener('online', () => (online = true));
    addEventListener('offline', () => (online = false));

    return {
        get entries() {
            return entries;
        },
        get online() {
            return online;
        },
        get syncing() {
            return syncing;
        },
        get needsSignIn() {
            return needsSignIn;
        },
        send: (request, label) => send(outbox, request, label, { discarding: left.discarding }),
        async discard(key) {
            left.discarding(key);
            await outbox.discard(key);
        },
        flush: () => outbox.flush(),
        async load() {
            await outbox.load();
            await outbox.flush();
        },
        onSent: left.onSent,
    };
}

const key = Symbol('workbook-offline');

/** Gives the page's outbox to the components below (call it where the client is created). */
export function setOffline(offline: Offline): void {
    setContext(key, offline);
}

/** The page's outbox. */
export function getOffline(): Offline {
    return getContext<Offline>(key);
}
