import { describe, expect, it } from 'vitest';
import repeatsJson from './fixtures/repeats.json';
import splitJson from './fixtures/split.json';
import textChecksJson from './fixtures/text-checks.json';
import datesSameJson from './fixtures/dates-same.json';
import valueListsJson from './fixtures/value-lists.json';
import knownValuesJson from './fixtures/known-values.json';
import {
    readLists,
    toDefinition,
    allItems,
    changedOn,
    dayOf,
    deviates,
    deviatesAt,
    duplicateOf,
    keyOf,
    knownText,
    measureText,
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
    type KnownValue,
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
    it('says what a summary’s line calculates', () => {
        const pallet = item({ key: 'pallet', kind: 'Repeat', repeat: { source: 'Rows', noun: 'pallet' } });
        const checklist: Definition = { sections: [{ title: '', items: [temperature, remarks, pallet] }] };
        const text = (measure: Parameters<typeof measureText>[1]['measure'], of?: string, to?: string): string =>
            measureText(checklist, { label: 'x', measure, line: 1, ...(of && { of }), ...(to && { to }) });
        expect(text('Highest', 'temperature')).toBe('highest of “temperature”');
        expect(text('Count', 'pallet')).toBe('count of each pallet');
        expect(text('Deviations')).toBe('count of deviations');
        expect(text('LongestTime', 'temperature', 'remarks')).toBe('longest time from “temperature” to “remarks”');
    });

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
        // in a checklist by the field's name; a run has the values in min, from, expect or format (W-53)
        expect(
            expected({
                ...remarks,
                kind: 'Number',
                max: 9,
                compare: [{ relation: 'AtLeast', field: 'Mileage', by: -10 }],
            }),
        ).toBe('at most 9, at least the known Mileage − 10');
        const exactly = { kind: 'Exactly' as const, written: ['KS-TR 1'], pattern: 'KS-TR 1', expected: true };
        expect(expected({ ...remarks, format: exactly })).toBe('KS-TR 1');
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
            error: { kind: 'parts', expected: 5, got: 2, rest: false },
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

    // each scan of split.json, by its key: the answers its code gives, at pallet 1
    function scan(key: string, code: string): Record<string, string> | string {
        const item = allItems(definition).find((i) => i.key === key);
        if (!item?.split) throw new Error(`no split on ${key}`);
        const result = splitCode(definition, `pallet.1.${key}`, item.split, code);
        if (!result.ok) return result.error.kind;
        return Object.fromEntries(
            [...result.filled, ...result.left].map((f) => [f.key.replace('pallet.1.', ''), f.value]),
        );
    }

    const gs1 = {
        sscc: '340123450000000017',
        batch: 'CH-4711',
        'best-before': '2027-03-31',
        weight: '12.5',
        quantity: '24',
    };
    it.each([
        ['with brackets', '(00)340123450000000017(10)CH-4711(15)270331(3101)000125(37)24'],
        ['raw, with GS after a batch', '00340123450000000017' + '10CH-4711\u001d' + '15270331' + '3101000125' + '3724'],
        [
            'raw, with a symbology identifier',
            ']C100340123450000000017' + '10CH-4711\u001d' + '152703313101000125' + '37000024',
        ],
        ['with ␝ for GS', ']d200340123450000000017' + '10CH-4711\u241d' + '152703313101000125' + '3724'],
        [
            'in an ISO/IEC 15434 envelope',
            '[)>\u001e05\u001d00340123450000000017' + '10CH-4711\u001d' + '1527033131010001253724\u001e\u0004',
        ],
        ['as a Digital Link', 'https://id.gs1.org/00/340123450000000017/10/CH-4711?15=270331&3101=000125&37=24'],
    ])('reads GS1 %s', (_, code) => {
        expect(scan('gs1-label', code)).toEqual(gs1);
    });

    it('reads a GS1 measure with its decimals and leaves out what the code doesn’t hold', () => {
        expect(scan('gs1-label', '(00)340123450000000017(3103)012500')).toEqual({
            sscc: '340123450000000017',
            weight: '12.500',
        });
        expect(scan('gs1-label', '(01)09506000134352(17)270331')).toBe('nothing');
        expect(scan('gs1-label', 'CH-4711')).toBe('unreadable');
        expect(scan('gs1-label', '(19)4711')).toBe('unreadable');
    });

    it('reads data identifiers, in an envelope or separated by GS', () => {
        const expected = { part: '4711-A', batch: 'L2026', quantity: '24', 'best-before': '2027-03-31' };
        expect(scan('di-label', '[)>\u001e06\u001dP4711-A\u001d1TL2026\u001dQ24\u001d14D20270331\u001e\u0004')).toEqual(
            expected,
        );
        expect(scan('di-label', 'P4711-A\u001d1TL2026\u001dQ24\u001d14D20270331')).toEqual(expected);
    });

    it('reads named values in any order, names in any case', () => {
        expect(scan('pairs', 'ch=CH-4711; NVE=340123450000000017;X=1')).toEqual({
            sscc: '340123450000000017',
            batch: 'CH-4711',
        });
    });

    it('reads JSON, a nested value by its path', () => {
        expect(scan('json-label', '{"SSCC":"340123450000000017","lot":{"number":"CH-4711"},"qty":24}')).toEqual({
            sscc: '340123450000000017',
            batch: 'CH-4711',
            quantity: '24',
        });
        expect(scan('json-label', 'not json')).toBe('unreadable');
    });

    it('reads a link’s parameters', () => {
        expect(scan('link', 'https://supplier.example/p?lot=CH-4711&exp=2027-03-31')).toEqual({
            batch: 'CH-4711',
            'best-before': '2027-03-31',
        });
        expect(scan('link', 'CH-4711')).toBe('unreadable');
    });

    it('reads fixed positions, the last to the end', () => {
        expect(scan('fixed', '340123450000000017CH4711 P-99')).toEqual({
            sscc: '340123450000000017',
            batch: 'CH4711',
            part: 'P-99',
        });
    });

    it('skips the parts after ..., and refuses more parts without it', () => {
        expect(scan('short', '340123450000000017|whatever|else')).toEqual({ sscc: '340123450000000017' });
        expect(scan('short', '340123450000000017')).toEqual({ sscc: '340123450000000017' });
        expect(scan('pallet-label', '340123450000000017;x;270331;1;ok;more')).toBe('parts');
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

describe('duplicateOf', () => {
    // the same cases as ChecklistAnswersTests.AUniqueAnswerAnEarlierInstanceGaveIsADuplicate, on repeats.json
    const definition = parseDefinition(JSON.stringify(repeatsJson));
    it.each([
        ['pallet.1.label=C-1', 'pallet.2.label', 'C-1', 'pallet.1.label'],
        ['pallet.1.label=C-1', 'pallet.2.label', ' c-1 ', 'pallet.1.label'],
        ['pallet.1.label=C-1', 'pallet.2.label', 'C-2', undefined],
        ['pallet.1.label=C-1', 'pallet.1.label', 'C-1', undefined],
        ['pallet.2.label=C-1;pallet.1.label=C-1', 'pallet.2.label', 'C-1', undefined],
        ['pallet.2.label=C-1;pallet.1.label=C-1', 'pallet.1.label', 'C-1', 'pallet.2.label'],
        ['document.cmr.number=7;document.delivery-note.number=7', 'document.delivery-note.number', '7', undefined],
        ['seal.1.seal-number=S-1', 'seal.2.seal-number', 'S-1', undefined],
    ])('%s, then %s = %s: the same as %s', (given, key, value, earlier) => {
        const answers = new Map(
            given.split(';').map((p) => {
                const [k = '', v = ''] = p.split('=');
                return [k, { value: v, note: null }] as const;
            }),
        );
        expect(duplicateOf(definition, answers, key, value)).toBe(earlier);
    });

    it('keeps a run open while a duplicate has no note', () => {
        const answers = new Map([
            ['pallets', { value: '2', note: null }],
            ['pallet.1.label', { value: 'C-1', note: null }],
            ['pallet.2.label', { value: 'C-1', note: null as string | null }],
        ]);
        expect(open(definition, answers).unexplained.map((a) => a.key)).toEqual(['pallet.2.label']);
        answers.set('pallet.2.label', { value: 'C-1', note: 'Relabelled' });
        expect(open(definition, answers).unexplained).toEqual([]);
    });
});

describe('text checks', () => {
    // the server writes these cases with its own verdicts (TextChecksTests.ThePhonesTestsDecideTheSameCases)
    const cases = textChecksJson as unknown as {
        spec: string;
        item: Item;
        value: string;
        fits: boolean;
        deviates: boolean;
    }[];

    it.each(cases.map((c) => [c.spec, c.value, c] as const))(
        '%s: %s decides as the server does',
        (_spec, _value, c) => {
            expect([fits(c.item, c.value), deviates(c.item, c.value)]).toEqual([c.fits, c.deviates]);
        },
    );
});

describe('dates and same as', () => {
    // the server writes these cases with its own verdicts (DatesAndSameAsTests.ThePhonesTestsDecideTheSameCases)
    const cases = datesSameJson as unknown as {
        definition: unknown;
        answers: [string, string][];
        day: string;
        key: string;
        value: string;
        deviates: boolean;
    }[];

    it.each(cases.map((c) => [c.key, c.value, c] as const))('%s = %s decides as the server does', (_key, _value, c) => {
        const definition = parseDefinition(JSON.stringify(c.definition));
        const answers = new Map(c.answers.map(([k, v]) => [k, { value: v, note: null }]));
        const item = allItems(definition).find((i) => i.key === c.key.split('.').pop())!;
        expect(deviatesAt(definition, answers, c.key, item, c.value, c.day)).toBe(c.deviates);
    });

    it.each([
        ['2026-12-24T22:59:59Z', '2026-12-24'],
        ['2026-12-24T23:00:00Z', '2026-12-25'],
        ['2026-07-01T21:59:00Z', '2026-07-01'],
        ['2026-07-01T22:00:00Z', '2026-07-02'],
    ])('a run started at %s is on %s in the warehouse', (startedAt, day) => {
        expect(dayOf(startedAt)).toBe(day);
    });
});

describe('value lists (W-27)', () => {
    const fixture = valueListsJson as unknown as {
        sources: { source: string; mistake: string | null; lists: { name: string; values: string[] }[] }[];
        answers: { spec: string; item: Item; value: string; fits: boolean; deviates: boolean }[];
    };

    it.each(fixture.sources.map((c) => [JSON.stringify(c.source), c] as const))(
        '%s reads as the server does',
        (_s, c) => {
            expect(readLists(c.source)).toEqual({ lists: c.lists, mistake: c.mistake });
        },
    );

    it.each(fixture.answers.map((c) => [c.spec, c.value, c] as const))(
        '%s: %s decides as the server does',
        (_s, _v, c) => {
            expect([fits(c.item, c.value), deviates(c.item, c.value)]).toEqual([c.fits, c.deviates]);
        },
    );
});

describe("the preview's definition (an operation writes absent members as null)", () => {
    const answered = {
        sections: [
            {
                title: 'A',
                text: null,
                items: [
                    {
                        key: 'plate',
                        label: 'Plate',
                        kind: 'Text',
                        min: 4,
                        max: null,
                        check: null,
                        format: null,
                        list: null,
                        optional: false,
                        children: [],
                    },
                ],
            },
        ],
    };

    it('reads as the stored definition', () => {
        const item = toDefinition(answered).sections[0]?.items[0];
        expect(item).toEqual({ key: 'plate', label: 'Plate', kind: 'Text', min: 4, optional: false, children: [] });
        // with the nulls, max would be "present" and every text a deviation
        expect(item && deviates(item, 'B-AB 123')).toBe(false);
    });
});

describe('what is known about the asset (W-50)', () => {
    it('says what a completed checklist changed, by the fields its answers update', () => {
        const none = { text: null, number: null, date: null, flag: null };
        const asset = {
            type: 'Trailer',
            updates: [
                { item: 'km', field: 'mileage', label: 'Mileage', kind: 'WholeNumber' as const, unit: 'km' },
                { item: 'lift', field: 'tail-lift', label: 'Tail lift', kind: 'YesNo' as const },
            ],
        };
        expect(
            changedOn(asset, [
                { ...none, field: 'tail-lift', flag: false },
                { ...none, field: 'mileage', number: 0 },
                { ...none, field: 'unknown', text: 'x' },
            ]),
        ).toEqual([
            { label: 'Tail lift', kind: 'YesNo', value: 'no' },
            { label: 'Mileage', kind: 'WholeNumber', value: '0', unit: 'km' },
        ]);
    });

    // the PDF writes them the same (RunOnAssetTests reads the same cases)
    it.each(knownValuesJson as { known: KnownValue; shown: string }[])('reads $shown', ({ known, shown: wanted }) => {
        expect(knownText(known, { yes: 'Yes', no: 'No', empty: 'not filled in' })).toBe(wanted);
    });
});
