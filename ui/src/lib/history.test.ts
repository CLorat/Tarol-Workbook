import type { ChangedField } from '@clorat/tarol-svelte';
import { describe, expect, it } from 'vitest';
import { assistantOf, shownFields } from './history';

const names = [{ client: 'mcp:c-1', name: 'Claude' }];

describe('the assistant a change came through', () => {
    it('is named by its client id', () => {
        expect(assistantOf('mcp:c-1', names)).toBe('Claude');
    });
    it('is an assistant without a name when the host has none for it', () => {
        expect(assistantOf('mcp:c-2', names)).toBeNull();
        expect(assistantOf('mcp', names)).toBeNull();
    });
    it('is none for a change in the app, also with the same app registration, and for older changes', () => {
        expect(assistantOf('c-1', names)).toBeUndefined();
        expect(assistantOf('mcpx', names)).toBeUndefined();
        expect(assistantOf(null, names)).toBeUndefined();
        expect(assistantOf(undefined, names)).toBeUndefined();
    });
});

describe('the fields of a change', () => {
    const field = (name: string, before: unknown, after: unknown): ChangedField => ({
        field: name,
        before,
        after,
        beforeWithheld: false,
        afterWithheld: false,
    });
    it('leave out the text, ids and what was and is nothing', () => {
        const fields = [
            field('customer', null, null),
            field('definition', null, '{}'),
            field('draft', 'a', 'b'),
            field('publishedBy', null, 'ada'),
            field('title', 'Old', 'New'),
        ];
        expect(shownFields(fields).map((f) => f.field)).toEqual(['title']);
    });
    it('show a value that was taken away', () => {
        expect(shownFields([field('customer', 'Müller', null)])).toHaveLength(1);
    });
});
