// The phone without a network (W-35): an answer is kept and sent later with the same key, the answers show what waits, a
// refusal after the network is back stays for the worker to see, and a photo waits like an answer. The client and the outbox
// are tarol-client's own; only `fetch` is a stand-in.
import { createClient } from '@clorat/tarol-client';
import { createOutbox, memoryStore, type Outbox } from '@clorat/tarol-client/outbox';
import { describe, expect, it } from 'vitest';
import { requests, type RunId } from './api';
import type { Given } from './checklist';
import { departures, keptOf, keptPhotos, leftAsSent, send, withKept } from './offline';

const run = '0198f6f0-0000-7000-8000-000000000001' as RunId;
const other = '0198f6f0-0000-7000-8000-000000000002' as RunId;

interface Call {
    readonly path: string;
    readonly key: string | null;
    readonly body: unknown;
}

interface Backend {
    fetch: typeof fetch;
    calls: Call[];
    down: boolean;
    replies: (() => Response | Promise<Response>)[];
}

/** A backend stand-in: `down` fails like a lost network; otherwise the next reply (default 204) answers. */
function backend(): Backend {
    const state: Backend = {
        calls: [],
        down: false,
        replies: [],
        fetch: async (input: RequestInfo | URL, init?: RequestInit) => {
            if (state.down) throw new TypeError('Failed to fetch');
            const headers = new Headers(init?.headers);
            const body = init?.body;
            state.calls.push({
                path: new URL(input instanceof Request ? input.url : input, 'http://phone').pathname,
                key: headers.get('idempotency-key'),
                body: typeof body === 'string' ? JSON.parse(body) : body,
            });
            const reply = state.replies.shift();
            return reply ? await reply() : new Response(null, { status: 204 });
        },
    };
    return state;
}

const refusal = (code: string): Response =>
    new Response(JSON.stringify({ title: code, status: 422, code }), {
        status: 422,
        headers: { 'content-type': 'application/problem+json' },
    });

function setup(): { b: Backend; outbox: Outbox } {
    const b = backend();
    const client = createClient({ baseUrl: '', fetch: b.fetch, retries: 0 });
    // no timers in a test: the delays never pass, a test flushes itself
    const outbox = createOutbox({
        client,
        store: memoryStore(),
        scope: () => 'tenant/kim',
        online: () => !b.down,
        delays: [3_600_000],
        flushOnOnline: false,
    });
    return { b, outbox };
}

const answerOf = (item: string, value: string, note: string | null = null, reason: string | null = null) =>
    requests.answerItem({ run, item, value, note, reason });

const server = new Map<string, Given>([['seal', { value: 'yes', note: null }]]);

describe('an answer without a network', () => {
    it('is kept, shows among the answers as waiting, and is sent once with its key when the network is back', async () => {
        const { b, outbox } = setup();
        b.down = true;
        expect(await send(outbox, answerOf('pallets', '12'), 'outbox.answer')).toEqual({ state: 'kept' });
        expect(b.calls).toEqual([]);
        const kept = keptOf(run, outbox.entries);
        expect(kept).toMatchObject([
            { kind: 'outbox.answer', item: 'pallets', value: '12', note: null, state: 'waiting' },
        ]);
        expect(withKept(server, kept)).toEqual(
            new Map([
                ['seal', { value: 'yes', note: null }],
                ['pallets', { value: '12', note: null }],
            ]),
        );

        b.down = false;
        const before = outbox.entries;
        await outbox.flush();
        expect(b.calls).toEqual([
            {
                path: `/api/runs/${run}/answer-item`,
                key: before[0]?.key,
                body: { item: 'pallets', value: '12', note: null, reason: null },
            },
        ]);
        expect(outbox.entries).toEqual([]);
        // gone because the server took it: the runner holds it until the run is read again
        expect(leftAsSent(before, outbox.entries, new Set())).toEqual(before);
        expect(keptOf(run, outbox.entries, before)).toMatchObject([{ item: 'pallets', state: 'sent' }]);
    });

    it('sends several in the order they were given, a later answer to the same question last', async () => {
        const { b, outbox } = setup();
        b.down = true;
        await send(outbox, answerOf('pallets', '12'), 'outbox.answer');
        await send(outbox, requests.clearAnswer({ run, item: 'seal', reason: 'wrong door' }), 'outbox.clear');
        await send(outbox, answerOf('pallets', '13', null, 'miscounted'), 'outbox.answer');
        const kept = keptOf(run, outbox.entries);
        expect(kept.map((k) => [k.kind, k.item, k.state])).toEqual([
            ['outbox.answer', 'pallets', 'waiting'],
            ['outbox.clear', 'seal', 'waiting'],
            ['outbox.answer', 'pallets', 'waiting'],
        ]);
        // the clearing takes the server's answer away, the later answer wins
        expect(withKept(server, kept)).toEqual(new Map([['pallets', { value: '13', note: null }]]));
        b.down = false;
        await outbox.flush();
        expect(b.calls.map((c) => c.body)).toEqual([
            { item: 'pallets', value: '12', note: null, reason: null },
            { item: 'seal', reason: 'wrong door' },
            { item: 'pallets', value: '13', note: null, reason: 'miscounted' },
        ]);
    });

    it('keeps the same key on every attempt, so the server applies it once', async () => {
        const { b, outbox } = setup();
        // the request arrives, the answer is lost: a 503 from the proxy
        b.replies.push(() => new Response(null, { status: 503 }));
        expect(await send(outbox, answerOf('pallets', '12'), 'outbox.answer')).toEqual({ state: 'kept' });
        await outbox.flush();
        expect(b.calls).toHaveLength(2);
        expect(b.calls[0]?.key).toBeTruthy();
        expect(b.calls[1]?.key).toBe(b.calls[0]?.key);
        expect(outbox.entries).toEqual([]);
    });

    it('leaves another run’s changes out', async () => {
        const { b, outbox } = setup();
        b.down = true;
        await send(
            outbox,
            requests.answerItem({ run: other, item: 'pallets', value: '7', note: null, reason: null }),
            'outbox.answer',
        );
        await send(outbox, requests.addPhoto({ run: other, item: 'damage', photo: new Blob(['x']) }), 'outbox.photo');
        expect(outbox.entries).toHaveLength(2);
        expect(keptOf(run, outbox.entries)).toEqual([]);
        expect(keptOf(other, outbox.entries)).toHaveLength(2);
    });
});

describe('the server decides', () => {
    it('a refusal while the worker waits is the answer’s outcome, and nothing is kept', async () => {
        const { b, outbox } = setup();
        b.replies.push(() => refusal('Run.NoteRequired'));
        const discarded: string[] = [];
        const sent = await send(outbox, answerOf('pallets', '99'), 'outbox.answer', {
            discarding: (key) => discarded.push(key),
        });
        expect(sent).toMatchObject({
            state: 'refused',
            failed: { violation: { kind: 'error', code: 'Run.NoteRequired' } },
        });
        expect(outbox.entries).toEqual([]);
        expect(discarded).toHaveLength(1);
    });

    it('a refusal after the network is back stays, is no answer, and doesn’t hold up the next one', async () => {
        const { b, outbox } = setup();
        b.down = true;
        await send(outbox, answerOf('pallets', '99'), 'outbox.answer');
        await send(outbox, answerOf('carrier', 'DHL'), 'outbox.answer');
        b.down = false;
        b.replies.push(() => refusal('Run.NoteRequired'));
        const before = outbox.entries;
        await outbox.flush();
        const kept = keptOf(run, outbox.entries);
        expect(kept).toMatchObject([
            { item: 'pallets', value: '99', state: 'refused', violation: { kind: 'error', code: 'Run.NoteRequired' } },
        ]);
        expect(withKept(server, kept).has('pallets')).toBe(false);
        expect(b.calls.map((c) => (c.body as { item: string }).item)).toEqual(['pallets', 'carrier']);
        // only the one the server took left as sent
        expect(leftAsSent(before, outbox.entries, new Set()).map((e) => e.sequence)).toEqual([2]);
        // discarded by the worker: not "sent"
        const refused = outbox.entries;
        await outbox.discard(kept[0]?.key ?? '');
        expect(leftAsSent(refused, outbox.entries, new Set([kept[0]?.key ?? '']))).toEqual([]);
    });
});

describe('what the server took', () => {
    it('is told once per entry; a refused and a discarded entry are not among it', async () => {
        const { b, outbox } = setup();
        const left = departures(outbox);
        const sent: string[] = [];
        left.onSent((entries) => sent.push(...entries.map((e) => (e.request.body as { item: string }).item)));
        b.down = true;
        await send(outbox, answerOf('pallets', '99'), 'outbox.answer');
        await send(outbox, answerOf('carrier', 'DHL'), 'outbox.answer');
        expect(sent).toEqual([]);
        b.down = false;
        b.replies.push(() => refusal('Run.NoteRequired'));
        await outbox.flush();
        expect(sent).toEqual(['carrier']);
        const refused = outbox.failed[0]?.key ?? '';
        left.discarding(refused);
        await outbox.discard(refused);
        expect(outbox.entries).toEqual([]);
        expect(sent).toEqual(['carrier']);
    });
});

describe('a network that doesn’t answer', () => {
    it('doesn’t keep the worker waiting: the answer is kept after the patience, a later refusal stays', async () => {
        const { b, outbox } = setup();
        let answer: (response: Response) => void = () => undefined;
        b.replies.push(() => new Promise<Response>((resolve) => (answer = resolve)));
        const discarded: string[] = [];
        const sent = await send(outbox, answerOf('pallets', '99'), 'outbox.answer', {
            patience: 20,
            discarding: (key) => discarded.push(key),
        });
        expect(sent).toEqual({ state: 'kept' });
        expect(keptOf(run, outbox.entries)).toMatchObject([{ item: 'pallets', state: 'waiting' }]);
        answer(refusal('Run.RunClosed'));
        await expect.poll(() => keptOf(run, outbox.entries)[0]?.state).toBe('refused');
        expect(discarded).toEqual([]);
    });

    it('sends an answer given while an earlier one is on its way, with no further call (WS-32 (a))', async () => {
        const { b, outbox } = setup();
        let answer: (response: Response) => void = () => undefined;
        b.replies.push(() => new Promise<Response>((resolve) => (answer = resolve)));
        const first = send(outbox, answerOf('pallets', '12'), 'outbox.answer');
        await expect.poll(() => b.calls.length).toBe(1);
        const second = send(outbox, answerOf('carrier', 'DHL'), 'outbox.answer');
        await expect.poll(() => outbox.entries.length).toBe(2);
        answer(new Response(null, { status: 204 }));
        expect(await first).toEqual({ state: 'sent' });
        expect(await second).toEqual({ state: 'sent' });
        // one request each, in the order given, each with a key of its own
        expect(b.calls.map((c) => (c.body as { item: string }).item)).toEqual(['pallets', 'carrier']);
        expect(new Set(b.calls.map((c) => c.key)).size).toBe(2);
        expect(outbox.entries).toEqual([]);
    });

    it('a refusal of an answer given while an earlier one is on its way is that answer’s outcome', async () => {
        const { b, outbox } = setup();
        let answer: (response: Response) => void = () => undefined;
        b.replies.push(() => new Promise<Response>((resolve) => (answer = resolve)));
        b.replies.push(() => refusal('Run.NoteRequired'));
        const discarded: string[] = [];
        const first = send(outbox, answerOf('pallets', '12'), 'outbox.answer');
        await expect.poll(() => b.calls.length).toBe(1);
        const second = send(outbox, answerOf('carrier', 'DHL'), 'outbox.answer', {
            discarding: (key) => discarded.push(key),
        });
        await expect.poll(() => outbox.entries.length).toBe(2);
        answer(new Response(null, { status: 204 }));
        expect(await first).toEqual({ state: 'sent' });
        expect(await second).toMatchObject({
            state: 'refused',
            failed: { status: 422, violation: { kind: 'error', code: 'Run.NoteRequired' } },
        });
        expect(b.calls).toHaveLength(2);
        // shown at the question, so nothing of it is kept
        expect(outbox.entries).toEqual([]);
        expect(discarded).toHaveLength(1);
    });

    it('an answer given while an earlier one fails for the network waits behind it, and both go in order', async () => {
        const { b, outbox } = setup();
        let answer: (response: Response) => void = () => undefined;
        b.replies.push(() => new Promise<Response>((resolve) => (answer = resolve)));
        const first = send(outbox, answerOf('pallets', '12'), 'outbox.answer');
        await expect.poll(() => b.calls.length).toBe(1);
        const second = send(outbox, answerOf('carrier', 'DHL'), 'outbox.answer');
        await expect.poll(() => outbox.entries.length).toBe(2);
        answer(new Response(null, { status: 503 }));
        expect(await first).toEqual({ state: 'kept' });
        expect(await second).toEqual({ state: 'kept' });
        // the later answer was not sent past the earlier one
        expect(b.calls).toHaveLength(1);
        expect(keptOf(run, outbox.entries).map((k) => [k.item, k.state])).toEqual([
            ['pallets', 'waiting'],
            ['carrier', 'waiting'],
        ]);
        await outbox.flush();
        expect(b.calls.map((c) => (c.body as { item: string }).item)).toEqual(['pallets', 'pallets', 'carrier']);
        expect(b.calls[1]?.key).toBe(b.calls[0]?.key);
        expect(outbox.entries).toEqual([]);
    });
});

describe('a photo without a network', () => {
    it('waits with its file, counts for its question, and is sent as multipart', async () => {
        const { b, outbox } = setup();
        b.down = true;
        const photo = new Blob(['jpeg'], { type: 'image/jpeg' });
        expect(await send(outbox, requests.addPhoto({ run, item: 'damage', photo }), 'outbox.photo')).toEqual({
            state: 'kept',
        });
        const kept = keptOf(run, outbox.entries);
        expect(kept).toMatchObject([{ kind: 'outbox.photo', item: 'damage', state: 'waiting' }]);
        expect(keptPhotos(kept)).toEqual(new Map([['damage', 1]]));
        // no answer: a photo question has none
        expect(withKept(server, kept)).toEqual(server);
        b.down = false;
        await outbox.flush();
        expect(b.calls).toHaveLength(1);
        const form = b.calls[0]?.body;
        expect(form).toBeInstanceOf(FormData);
        const sent = (form as FormData).get('photo');
        expect(sent).toBeInstanceOf(Blob);
        expect(await (sent as Blob).text()).toBe('jpeg');
        expect(JSON.parse(await ((form as FormData).get('input') as Blob).text())).toEqual({ run, item: 'damage' });
    });
});
