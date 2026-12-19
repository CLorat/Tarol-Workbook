import { describe, expect, it } from 'vitest';
import {
    deviates,
    expected,
    fits,
    normalizeNumber,
    open,
    parseDefinition,
    shown,
    showing,
    type Definition,
    type Given,
    type Item,
} from './checklist';

function item(partial: Partial<Item> & Pick<Item, 'key' | 'kind'>): Item {
    return { label: partial.key, options: [], expect: [], optional: false, children: [], line: 1, ...partial };
}

const temperature = item({ key: 'temperature', kind: 'Number', unit: '°C', min: 2, max: 8 });
const sealNumber = item({ key: 'seal-number', kind: 'Text', when: { values: ['no'], deviation: false } });
const seal = item({ key: 'seal', kind: 'YesNo', expect: ['yes'], children: [sealNumber] });
const remarks = item({ key: 'remarks', kind: 'Text', optional: true });
const definition: Definition = { sections: [{ title: 'Arrival', items: [temperature, seal, remarks] }] };

const answers = (entries: Record<string, Given>): Map<string, Given> => new Map(Object.entries(entries));

describe('checklist', () => {
    it('reads what the server parser writes, and an empty definition', () => {
        expect(parseDefinition('')).toEqual({ sections: [] });
        expect(parseDefinition(JSON.stringify(definition)).sections[0]?.items).toHaveLength(3);
    });

    it('takes answers as the server does', () => {
        expect(fits(temperature, '4.5')).toBe(true);
        expect(fits(temperature, '4,5')).toBe(false);
        expect(fits(item({ key: 'c', kind: 'Count' }), '-1')).toBe(false);
        expect(fits(item({ key: 'd', kind: 'Date' }), '2027-02-30')).toBe(true); // the server refuses it; the field never sends it
        expect(fits(item({ key: 'm', kind: 'ManyOf', options: ['a', 'b'] }), 'a\na')).toBe(false);
        expect(fits(item({ key: 'k', kind: 'Check' }), 'done')).toBe(true);
    });

    it('finds deviations outside a range or an expected answer', () => {
        expect(deviates(temperature, '8')).toBe(false);
        expect(deviates(temperature, '8.5')).toBe(true);
        expect(deviates(seal, 'no')).toBe(true);
        expect(deviates(temperature, 'warm')).toBe(false);
    });

    it('shows a condition’s items for its answer only', () => {
        expect(showing(definition, answers({ seal: { value: 'yes', note: null } })).map((i) => i.key)).not.toContain(
            'seal-number',
        );
        expect(showing(definition, answers({ seal: { value: 'no', note: 'x' } })).map((i) => i.key)).toContain(
            'seal-number',
        );
    });

    it('names what keeps a run open', () => {
        const state = open(
            definition,
            answers({ temperature: { value: '12', note: null }, seal: { value: 'no', note: 'broken' } }),
        );
        expect(state.missing.map((i) => i.key)).toEqual(['seal-number']);
        expect(state.unexplained.map((i) => i.key)).toEqual(['temperature']);
        expect(
            open(
                definition,
                answers({
                    temperature: { value: '5', note: null },
                    seal: { value: 'yes', note: null },
                }),
            ),
        ).toEqual({ missing: [], unexplained: [] });
    });

    it('writes ranges, answers and numbers for people', () => {
        expect(expected(temperature)).toBe('2 to 8 °C');
        expect(expected(seal)).toBe('yes');
        expect(expected(remarks)).toBeNull();
        expect(shown(temperature, '4.5')).toBe('4.5 °C');
        expect(shown(seal, 'no')).toBe('No');
        expect(normalizeNumber(' 4,5 ')).toBe('4.5');
        expect(normalizeNumber('four')).toBeNull();
    });
});
