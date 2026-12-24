import { describe, expect, it } from 'vitest';
import repeatsJson from './fixtures/repeats.json';
import splitJson from './fixtures/split.json';
import {
    allItems,
    deviates,
    keyOf,
    rows,
    showingIn,
    sectionShows,
    expected,
    fits,
    normalizeNumber,
    enoughPhotos,
    photoCounts,
    offered,
    normalizeDate,
    open,
    overwrites,
    parseDefinition,
    shown,
    showing,
    splitCode,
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
        expect(fits(item({ key: 's', kind: 'Scan' }), '340123450000000017')).toBe(true);
        expect(fits(item({ key: 's', kind: 'Scan' }), '  ')).toBe(false);
        expect(deviates(item({ key: 's', kind: 'Scan' }), 'x')).toBe(false);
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

    it('makes keys as the server does', () => {
        expect(keyOf('Ladungssicherung geprüft')).toBe('ladungssicherung-geprueft');
        expect(keyOf('Größe & Maße (cm)')).toBe('groesse-masse-cm');
        expect(keyOf('Café crème')).toBe('cafe-creme');
        expect(keyOf('  --  ')).toBe('');
        expect(keyOf('delivery note')).toBe('delivery-note');
    });
});

// the checklist of the server's ChecklistAnswersTests, as its parser writes it (a server test keeps the file in step), and
// the same cases
describe('repeats and references', () => {
    const repeats = repeatsJson as Definition;
    const keys = (entries: Record<string, string>): string[] =>
        showing(repeats, new Map(Object.entries(entries).map(([k, value]) => [k, { value, note: null }]))).map(
            (a) => a.key,
        );

    it('asks a repeat’s questions once per instance', () => {
        expect(keys({ pallets: '2', 'pallet.2.condition': 'damaged', documents: 'delivery note', seal: '1' })).toEqual([
            'pallets',
            'pallet',
            'pallet.1.label',
            'pallet.1.condition',
            'pallet.2.label',
            'pallet.2.condition',
            'pallet.2.photo-of-the-damage',
            'documents',
            'document',
            'document.delivery-note.number',
            'seal',
            'seal.1.seal-number',
        ]);
    });

    it('looks at another question’s answer anywhere', () => {
        expect(keys({ pallets: '2' })).not.toContain('forklift-used');
        expect(keys({ pallets: '3' })).toContain('forklift-used');
        expect(keys({})).not.toContain('forklift-used');
        expect(keys({ pallets: '10', seal: '1' })).toContain('seal.1.second-seal');
        expect(keys({ pallets: '9', seal: '1' })).not.toContain('seal.1.second-seal');
    });

    it('shows a section for another question’s answer', () => {
        expect(keys({ documents: 'delivery note' })).not.toContain('customs-stamp');
        expect(keys({ documents: 'CMR\ndelivery note' })).toContain('customs-stamp');
        const customs = repeats.sections[1];
        expect(customs && sectionShows(repeats, customs, new Map())).toBe(false);
    });

    it('stops instances at the limit', () => {
        expect(keys({ seal: '1000' }).filter((k) => k.endsWith('.seal-number'))).toHaveLength(100);
        const seal = repeats.sections[0]?.items.find((i) => i.key === 'seal');
        expect(seal && fits(seal, '101')).toBe(false);
        expect(seal && fits(seal, '0')).toBe(true);
    });

    it('names the open questions of every instance', () => {
        const given = (entries: Record<string, [string, string | null]>): Map<string, Given> =>
            new Map(Object.entries(entries).map(([k, [value, note]]) => [k, { value, note }]));
        const answered = {
            pallets: ['2', null],
            'pallet.1.label': ['A', null],
            'pallet.1.condition': ['ok', null],
            'pallet.2.label': ['B', null],
            documents: ['delivery note', null],
            'document.delivery-note.number': ['1', null],
            'forklift-used': ['done', null],
        } satisfies Record<string, [string, string | null]>;
        expect(open(repeats, given(answered)).missing.map((a) => a.key)).toEqual(['pallet.2.condition']);
        const damaged = open(repeats, given({ ...answered, 'pallet.2.condition': ['damaged', null] }));
        expect(damaged.missing.map((a) => a.key)).toEqual(['pallet.2.photo-of-the-damage']);
        expect(damaged.unexplained.map((a) => a.key)).toEqual(['pallet.2.condition']);
        expect(open(repeats, given({ ...answered, 'pallet.2.condition': ['ok', null] }))).toEqual({
            missing: [],
            unexplained: [],
        });
    });
});

describe('photo', () => {
    it('completes with its photos, as the server does', () => {
        const damage = item({ key: 'damage', kind: 'Photo', min: 2, max: 3 });
        const definition: Definition = { sections: [{ title: '', items: [damage] }] };
        expect(fits(damage, '1')).toBe(false);
        expect(enoughPhotos(damage, 1)).toBe(false);
        expect(enoughPhotos(damage, 2)).toBe(true);
        expect(enoughPhotos(item({ key: 'extra', kind: 'Photo', optional: true }), 0)).toBe(true);
        expect(enoughPhotos(item({ key: 'one', kind: 'Photo' }), 0)).toBe(false);
        expect(open(definition, new Map()).missing.map((a) => a.key)).toEqual(['damage']);
        const counts = photoCounts([{ item: 'damage' }, { item: 'damage' }]);
        expect(open(definition, new Map(), counts).missing).toEqual([]);
    });
});

describe('scan', () => {
    it('reads the formats the server writes and names them as the printer does', () => {
        const repeats = parseDefinition(JSON.stringify(repeatsJson));
        const label = repeats.sections[0]!.items[1]!.children[0]!;
        expect(label.kind).toBe('Scan');
        expect(label.options).toEqual(['code_128', 'qr_code']);
        expect(offered(label)).toEqual(['Code 128', 'QR code']);
    });
});

describe('overwrites', () => {
    // the same cases as ChecklistAnswersTests.ReplacingASavedAnswerNeedsAReason
    const repeats = parseDefinition(JSON.stringify(repeatsJson));
    const named = (key: string): Item => {
        const found = allItems(repeats).find((i) => i.key === key);
        if (!found) throw new Error(key);
        return found;
    };
    const cases: [string, string | null, string | null, string, string | null, boolean][] = [
        ['pallets', null, null, '2', null, false],
        ['pallets', '2', null, '2', null, false],
        ['pallets', '2', null, '3', null, true],
        ['seal', '1', null, '2', null, false],
        ['seal', '2', null, '1', null, true],
        ['label', 'A-1', null, 'A-2', null, true],
        ['condition', 'damaged', 'torn', 'damaged', 'torn wrap', true],
    ];
    it.each(cases)('%s: %s (note %s) → %s (note %s)', (key, saved, savedNote, value, note, expected) => {
        const given = saved === null ? undefined : { value: saved, note: savedNote };
        expect(overwrites(named(key), given, value, note)).toBe(expected);
    });
});

describe('rows', () => {
    it('puts a heading before each instance, as the PDF does', () => {
        const repeats = repeatsJson as Definition;
        const unloading = repeats.sections[0];
        if (!unloading) throw new Error('no section');
        const laid = rows(
            showingIn(repeats, unloading, new Map([['pallets', { value: '2', note: null }]])).slice(0, 6),
        ).map((r) => (r.kind === 'heading' ? `${r.instance.label}@${String(r.depth)}` : r.id));
        expect(laid).toEqual([
            'pallets',
            'pallet',
            'Pallet 1@0',
            'pallet.1.label',
            'pallet.1.condition',
            'Pallet 2@0',
            'pallet.2.label',
            'pallet.2.condition',
        ]);
    });
});

describe('split', () => {
    // split.json: written by the server (ChecklistAnswersTests.SplitSource)
    const definition = parseDefinition(JSON.stringify(splitJson));
    const label = allItems(definition).find((i) => i.key === 'pallet-label');
    if (!label?.split) throw new Error('no split');
    const split = label.split;

    it('fills the questions in the scan’s own instance, leaving out what - leaves out', () => {
        const result = splitCode(
            definition,
            'pallet.2.pallet-label',
            split,
            '340123450000000017;LOT-9;270331;12;Damaged',
        );
        expect(result.ok && result.filled.map((f) => [f.key, f.value])).toEqual([
            ['pallet.2.sscc', '340123450000000017'],
            ['pallet.2.best-before', '2027-03-31'],
            ['pallet.2.quantity', '12'],
            ['pallet.2.condition', 'damaged'],
        ]);
    });

    it('leaves a question unanswered for an empty part', () => {
        const result = splitCode(definition, 'pallet.1.pallet-label', split, '3401;;;;ok');
        expect(result.ok && result.filled.map((f) => f.key)).toEqual(['pallet.1.sscc', 'pallet.1.condition']);
    });

    it('refuses a code with another number of parts, or a part its question doesn’t take', () => {
        expect(splitCode(definition, 'pallet.1.pallet-label', split, '3401;x')).toEqual({
            ok: false,
            error: { kind: 'parts', expected: 5, got: 2 },
        });
        expect(splitCode(definition, 'pallet.1.pallet-label', split, '3401;x;2027-02-30;1;ok')).toEqual({
            ok: false,
            error: { kind: 'part', label: 'Best before', part: '2027-02-30' },
        });
    });

    it('leaves a part outside what its question expects for the worker, who adds the note a deviation needs', () => {
        const result = splitCode(definition, 'pallet.1.pallet-label', split, '3401;x;270301;100;ok');
        expect(result.ok && result.filled.map((f) => f.key)).toEqual([
            'pallet.1.sscc',
            'pallet.1.best-before',
            'pallet.1.condition',
        ]);
        expect(result.ok && result.left.map((f) => [f.item.label, f.value])).toEqual([['Quantity', '100']]);
    });

    it.each([
        ['2027-03-01', '2027-03-01'],
        ['20270301', '2027-03-01'],
        ['270301', '2027-03-01'],
        ['270200', '2027-02-28'],
        ['1.3.2027', '2027-03-01'],
        ['31.02.2027', null],
        ['next week', null],
    ])('reads the date %s', (text, date) => {
        expect(normalizeDate(text)).toBe(date);
    });
});
