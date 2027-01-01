import { describe, expect, it } from 'vitest';
import type { AssetField, FieldValue } from './api';
import { changesOf, freshKey, problemOf, toDos, valueOf, written } from './assets';
import json from './fixtures/asset-values.json';

const { fields, cases } = json as {
    fields: AssetField[];
    cases: { value: FieldValue; problem: string }[];
};
const field = (key: string): AssetField => fields.find((f) => f.key === key)!;
const filled = (key: string, content: Partial<FieldValue>): FieldValue => ({
    field: key,
    text: null,
    number: null,
    date: null,
    flag: null,
    ...content,
});
const words = { yes: 'Yes', no: 'No' };

describe('assets', () => {
    it.each(cases)('decides as the server does: $value.field is $problem', ({ value, problem }) => {
        expect(problemOf(field(value.field), value)).toBe(problem);
    });

    it('sends only what the form changed', () => {
        const stored = [filled('mileage', { number: 10 }), filled('remarks', { text: 'old' })];
        expect(changesOf(fields, stored, { mileage: 10, remarks: '  ', 'tail-lift': false, tread: null })).toEqual([
            filled('tail-lift', { flag: false }),
            filled('remarks', {}),
        ]);
        expect(changesOf(fields, stored, {})).toEqual([]);
    });

    it('makes the value of a text, a date and nothing', () => {
        expect(valueOf(field('remarks'), ' new floor ').text).toBe('new floor');
        expect(valueOf(field('next-inspection'), '2027-05-31').date).toBe('2027-05-31');
        expect(valueOf(field('next-inspection'), '')).toEqual(filled('next-inspection', {}));
    });

    it('asks for what is required and empty, and for what no longer fits, but for nothing of a retired field', () => {
        const values = [filled('status', { text: 'sold' }), filled('tail-lift', { flag: false })];
        expect(toDos(fields, values).map((d) => `${d.field.key} ${d.what}`)).toEqual([
            'mileage missing',
            'status unfit',
        ]);
    });

    it('makes a key of the label that the type does not have', () => {
        expect(freshKey('Nächste Prüfung', fields)).toBe('naechste-pruefung');
        expect(freshKey('Mileage', fields)).toBe('mileage-2');
        expect(freshKey('3. axle', fields)).toBe('axle');
        expect(freshKey('№ 1', fields)).toBe('field');
        expect(freshKey('a'.repeat(80), fields)).toMatch(/^[a-z][a-z0-9-]{0,59}$/);
    });

    it('writes a value with its unit', () => {
        expect(written(field('mileage'), filled('mileage', { number: 120500 }), words, 'en-CA')).toBe('120,500 km');
        expect(written(field('tail-lift'), filled('tail-lift', { flag: false }), words, 'en-CA')).toBe('No');
        expect(written(undefined, filled('gone', { date: '2027-05-31' }), words, 'en-CA')).toBe('2027-05-31');
    });
});
