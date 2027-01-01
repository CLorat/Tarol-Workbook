import { normalizeDate, readCode, type ReadError, type Split } from './codes';
import type { FieldKind, FieldValue, Measure } from './api';
// A published checklist as the runner reads it (the run's `definition`, JSON the server's parser wrote) and what answers
// mean for it: the same rules as the server's ChecklistAnswers (net/Workbook/Language), so the phone shows what the server
// will decide. The server decides: it refuses an answer that doesn't fit and a run that isn't complete.

export type ItemKind =
    | 'Check'
    | 'YesNo'
    | 'Number'
    | 'Count'
    | 'Text'
    | 'Scan'
    | 'Date'
    | 'Photo'
    | 'OneOf'
    | 'ManyOf'
    | 'Group'
    | 'Repeat'
    /** The asset's damages (W-52); a run has the questions in its place (DamageQuestions). */
    | 'Damages';

/**
 * When an item shows: the answer it looks at (its parent's, or `of`'s) is one of `values`, in the range, or a deviation;
 * with `not`, when it is none of these. An unanswered item meets no condition.
 */
export interface Condition {
    values: string[];
    deviation: boolean;
    of?: string;
    not?: boolean;
    min?: number;
    max?: number;
}

/** What a repeat's instances follow: a count's answer, a choice's chosen options, or rows the worker adds. */
export interface Repeat {
    source: 'Count' | 'Choices' | 'Rows';
    of?: string;
    noun: string;
}

export interface Item {
    key: string;
    label: string;
    kind: ItemKind;
    unit?: string;
    min?: number;
    max?: number;
    options: string[];
    expect: string[];
    optional: boolean;
    hint?: string;
    when?: Condition;
    children: Item[];
    line: number;
    repeat?: Repeat;
    /** A scan's split: the questions its code fills. */
    split?: Split;
    /** Whether its answer differs in every instance of its repeats (written only when true). */
    unique?: boolean;
    /** For a text or a scan: the format its answer has, or is expected to have (W-23). */
    format?: Format;
    /** For a text or a scan: the check digit its answer carries. */
    check?: 'gs1' | 'iso6346' | 'iban';
    digits?: boolean;
    capitals?: boolean;
    /** For a date: the earliest and latest expected day, `today+14` from the run's day or `2026-12-31` (W-24). */
    from?: string;
    to?: string;
    /** The key of the question whose answer this one is expected to be. */
    sameAs?: string;
    /** No other run of the checklist may have given this answer (`unique across runs`): the server finds them (W-26). */
    acrossRuns?: boolean;
    /** The value list the answers come from (`from Carriers`), or are expected to (W-27); a run has its values copied in. */
    list?: ValueList;
    /** The field of the asset its answer updates when the checklist is completed (`updates Mileage`, W-51). */
    updates?: string;
    /** In a run: the known damage it asks about, with its photos (RunPhoto). */
    damage?: { number: number; photos: string[] };
    /** How its answer compares with what is known about the asset (W-53); a run has the values in min, from, expect or format. */
    compare?: KnownRule[];
}

/** `at least Mileage`, `at most Mileage + 5000` or `same as known Licence plate`; `by` in the unit, or days for a date. */
export interface KnownRule {
    relation: 'AtLeast' | 'AtMost' | 'Same';
    field: string;
    by?: number;
}

/** A text's format: masks (`like "AA-9999"`) or a pattern, whole and case ignored. */
export interface Format {
    /** `Exactly` only in a run: the text known about the asset (W-53). */
    kind: 'Like' | 'Pattern' | 'Exactly';
    written: string[];
    pattern: string;
    description?: string;
    expected: boolean;
}

export interface Section {
    title: string;
    text?: string;
    items: Item[];
    when?: Condition;
}

export interface Definition {
    sections: Section[];
    /** What the delivery's reference on the start form looks like (`Reference is like "LS-99999"`); none: any. */
    reference?: Item;
    /** What the report calculates at its top (`Summary:`, W-44); the server calculates it (the operation SummarizeRun). */
    summary?: SummaryLine[];
    /** The asset it is about (`Asset is Trailer`, W-50). */
    asset?: AssetUse;
}

/** That a checklist is about an asset: its type's name, the fields it names (none: all that are filled in), and in a run what
 *  was known when it started (AssetUse). */
export interface AssetUse {
    type: string;
    show?: string[];
    known?: KnownValue[];
    /** In a run: the fields its answers update when it is completed (W-51). */
    updates?: FieldUpdate[];
}

/** An answer that updates a field of the asset: the question's key, and the field as it was when the run started. */
export interface FieldUpdate {
    item: string;
    field: string;
    label: string;
    kind: FieldKind;
    unit?: string;
}

/** What a completed checklist changed on the asset (AssetUse.Changed). */
export function changedOn(asset: AssetUse, values: readonly FieldValue[]): KnownValue[] {
    return values.flatMap((v): KnownValue[] => {
        const update = asset.updates?.find((u) => u.field === v.field);
        const content = v.text ?? v.number ?? v.date ?? (v.flag === null ? null : v.flag ? 'yes' : 'no');
        if (!update || content === null) return [];
        const known = { label: update.label, kind: update.kind, value: String(content) };
        return [update.unit === undefined ? known : { ...known, unit: update.unit }];
    });
}

/** One thing known about the asset at the start; without a value it was not filled in. */
export interface KnownValue {
    label: string;
    kind: FieldKind;
    value?: string;
    unit?: string;
}

/** A known value as the PDF writes it too (KnownValue.Shown): `120,500 km`, `Yes`, `not filled in`. */
export function knownText(known: KnownValue, words: { yes: string; no: string; empty: string }): string {
    if (known.value === undefined) return words.empty;
    if (known.kind === 'YesNo') return known.value === 'yes' ? words.yes : words.no;
    if (known.kind !== 'WholeNumber' && known.kind !== 'DecimalNumber') return known.value;
    // grouped as text: a number would lose digits
    const [whole = '', decimals] = known.value.split('.');
    const number = whole.replace(/\B(?=(\d{3})+$)/g, ',') + (decimals ? `.${decimals}` : '');
    return known.unit ? `${number} ${known.unit}` : number;
}

/** A line of the summary: `Total weight: sum of Weight`; `of` and `to` are keys. */
export interface SummaryLine {
    label: string;
    measure: Measure;
    of?: string;
    to?: string;
    line: number;
}

/** What a summary's line calculates, as an admin reads it in the preview: `sum of “Weight”`. */
export function measureText(definition: Definition, line: SummaryLine): string {
    const name = (key: string | undefined): string => {
        const item = allItems(definition).find((i) => i.key === key);
        return item?.kind === 'Repeat' ? `each ${item.label}` : `“${item?.label ?? key ?? ''}”`;
    };
    const between = `time from ${name(line.of)} to ${name(line.to)}`;
    switch (line.measure) {
        case 'Deviations':
            return 'count of deviations';
        case 'Time':
            return between;
        case 'TotalTime':
        case 'AverageTime':
        case 'ShortestTime':
        case 'LongestTime':
            return `${line.measure.replace('Time', '').toLowerCase()} ${between}`;
        default:
            return `${line.measure.toLowerCase()} of ${name(line.of)}`;
    }
}

export interface Diagnostic {
    line: number;
    message: string;
}

/** What the preview answers (the operation PreviewChecklist); no definition, null, when the text has mistakes. */
export interface ParseResult {
    definition: Definition | null;
    diagnostics: Diagnostic[];
    itemCount: number;
}

/** A given answer: the value and whether a note came with it. */
export interface Given {
    value: string;
    note: string | null;
}

/** A tick's answer. */
export const done = 'done';

/** Reads a run's definition; an empty text is an empty checklist. */
/**
 * A definition as the operations answer it (the preview): Tarol writes an absent member as null (W-30), the stored definition
 * leaves it out, and these rules ask `!== undefined`. Read with the nulls left out, both are the same.
 */
export function toDefinition(value: unknown): Definition {
    return JSON.parse(
        JSON.stringify(value, (_key, member: unknown) => (member === null ? undefined : member)),
    ) as Definition;
}

export function parseDefinition(json: string): Definition {
    if (json.trim() === '') return { sections: [] };
    return JSON.parse(json) as Definition;
}

/** Every item, depth first. */
export function allItems(definition: Definition): Item[] {
    const out: Item[] = [];
    const walk = (item: Item): void => {
        out.push(item);
        item.children.forEach(walk);
    };
    definition.sections.forEach((s) => {
        s.items.forEach(walk);
    });
    return out;
}

/** Whether a worker answers it: every kind but a group (a repeat answers with its number of rows). */
export function answered(item: Item): boolean {
    return (
        item.kind !== 'Group' && item.kind !== 'Damages' && (item.kind !== 'Repeat' || item.repeat?.source === 'Rows')
    );
}

/** The most instances a repeat has: a larger count or more rows ask no more. */
export const maxInstances = 100;

const keyLength = 60;
const accents: [string, string][] = [
    ['àáâãåāăą', 'a'],
    ['æ', 'ae'],
    ['çćčĉ', 'c'],
    ['ďđ', 'd'],
    ['èéêëēėęě', 'e'],
    ['ğ', 'g'],
    ['ìíîïīį', 'i'],
    ['ł', 'l'],
    ['ñńňņ', 'n'],
    ['òóôõøōő', 'o'],
    ['œ', 'oe'],
    ['řŕ', 'r'],
    ['śšşș', 's'],
    ['ťţț', 't'],
    ['ùúûūůűų', 'u'],
    ['ýÿ', 'y'],
    ['źžż', 'z'],
];
const umlauts: Record<string, string> = { ä: 'ae', ö: 'oe', ü: 'ue', ß: 'ss' };

/** The key a label gives, as the server's parser makes it: lowercase letters and digits joined by hyphens. */
export function keyOf(label: string): string {
    let text = '';
    for (const c of label.toLowerCase()) {
        if (umlauts[c] !== undefined) text += umlauts[c];
        else if (/[a-z0-9]/.test(c)) text += c;
        else if (/\p{L}/u.test(c)) text += accents.find(([letters]) => letters.includes(c))?.[1] ?? '-';
        else text += '-';
    }
    const key = text.replace(/-+/g, '-').replace(/^-|-$/g, '');
    return key.length <= keyLength ? key : key.slice(0, keyLength).replace(/-+$/, '');
}

/** One instance of a repeat: its id in answer keys (`3`, or an option's key) and what the worker reads ("Pallet 3"). */
export interface Instance {
    repeat: string;
    id: string;
    label: string;
}

/** One item as asked for the answers: its answer key (`pallet.3.label`), the instances around it and its indentation. */
export interface Asked {
    item: Item;
    key: string;
    instances: Instance[];
    depth: number;
}

/** The key an item's answer is stored under in the instances. */
export function keyIn(key: string, instances: readonly Instance[]): string {
    return instances.map((i) => `${i.repeat}.${i.id}.`).join('') + key;
}

/** The repeats around each item, outermost first, by the item's key. */
export function scopes(definition: Definition): Map<string, string[]> {
    const out = new Map<string, string[]>();
    const walk = (item: Item, around: string[]): void => {
        out.set(item.key, around);
        const inner = item.kind === 'Repeat' ? [...around, item.key] : around;
        item.children.forEach((c) => {
            walk(c, inner);
        });
    };
    definition.sections.forEach((s) => {
        s.items.forEach((i) => {
            walk(i, []);
        });
    });
    return out;
}

const longMax = 9223372036854775807n;

// a whole number as the server's long.TryParse reads it (digits only), or null
function whole(text: string): bigint | null {
    return /^\d+$/.test(text) && BigInt(text) <= longMax ? BigInt(text) : null;
}

class Context {
    private readonly scopes: Map<string, string[]>;
    private readonly items: Map<string, Item>;

    constructor(
        definition: Definition,
        private readonly answers: ReadonlyMap<string, Given>,
    ) {
        this.scopes = scopes(definition);
        this.items = new Map(allItems(definition).map((i) => [i.key, i]));
    }

    visit(item: Item, instances: Instance[], depth: number, out: Asked[]): void {
        out.push({ item, key: keyIn(item.key, instances), instances, depth });
        if (item.kind === 'Repeat') {
            for (const instance of this.instances(item, instances)) {
                const within = [...instances, instance];
                for (const child of item.children)
                    if (!child.when || this.holds(child.when, item, within)) this.visit(child, within, depth + 1, out);
            }
            return;
        }
        // a group's items stand where the group stands; a question's below it
        const inner = item.kind === 'Group' ? depth : depth + 1;
        for (const child of item.children)
            if (child.when ? this.holds(child.when, item, instances) : item.kind === 'Group')
                this.visit(child, instances, inner, out);
    }

    private instances(repeat: Item, instances: Instance[]): Instance[] {
        const spec = repeat.repeat;
        if (!spec) return [];
        const noun = spec.noun.charAt(0).toUpperCase() + spec.noun.slice(1);
        if (spec.source === 'Choices') {
            const choice = spec.of ? this.items.get(spec.of) : undefined;
            const chosen = choice ? this.answers.get(this.answerKey(choice.key, instances))?.value : undefined;
            if (!choice || chosen === undefined) return [];
            const options = choice.kind === 'ManyOf' ? many(chosen) : [chosen];
            return choice.options
                .filter((o) => options.includes(o))
                .slice(0, maxInstances)
                .map((o) => ({ repeat: repeat.key, id: keyOf(o), label: o }));
        }
        const counted =
            spec.source === 'Count' && spec.of ? this.answerKey(spec.of, instances) : keyIn(repeat.key, instances);
        const text = this.answers.get(counted)?.value;
        const n = text === undefined ? null : whole(text);
        if (n === null) return [];
        const count = Number(n < BigInt(maxInstances) ? n : BigInt(maxInstances));
        return Array.from({ length: count }, (_, i) => ({
            repeat: repeat.key,
            id: String(i + 1),
            label: `${noun} ${String(i + 1)}`,
        }));
    }

    // the answer key of an item seen from inside these instances: the instances of its own repeats
    private answerKey(key: string, instances: Instance[]): string {
        const scope = this.scopes.get(key) ?? [];
        return keyIn(
            key,
            instances.filter((i) => scope.includes(i.repeat)),
        );
    }

    holds(condition: Condition, parent: Item | null, instances: Instance[]): boolean {
        const target = condition.of !== undefined ? this.items.get(condition.of) : parent;
        if (!target) return false;
        const answer = this.answers.get(this.answerKey(target.key, instances));
        if (!answer) return false;
        const met = meets(condition, target, answer.value);
        return condition.not ? !met : met;
    }
}

function meets(condition: Condition, target: Item, answer: string): boolean {
    if (condition.deviation && deviates(target, answer)) return true;
    if (condition.min !== undefined || condition.max !== undefined) {
        if (!decimal.test(answer)) return false;
        const n = Number(answer);
        return (
            (condition.min === undefined || n >= condition.min) && (condition.max === undefined || n <= condition.max)
        );
    }
    return target.kind === 'ManyOf'
        ? many(answer).some((a) => condition.values.includes(a))
        : condition.values.includes(answer);
}

/** Whether a section shows for the answers: it has no condition, or its condition holds. */
export function sectionShows(definition: Definition, section: Section, answers: ReadonlyMap<string, Given>): boolean {
    return !section.when || new Context(definition, answers).holds(section.when, null, []);
}

/** The items of one section that show for the answers, depth first (none when the section doesn't show). */
export function showingIn(definition: Definition, section: Section, answers: ReadonlyMap<string, Given>): Asked[] {
    const context = new Context(definition, answers);
    if (section.when && !context.holds(section.when, null, [])) return [];
    const out: Asked[] = [];
    for (const item of section.items)
        if (!item.when || context.holds(item.when, null, [])) context.visit(item, [], 0, out);
    return out;
}

const decimal = /^-?\d+(\.\d+)?$/;
const day = /^\d{4}-\d{2}-\d{2}$/;

/** A many-of answer's options: one per line. */
export function many(value: string): string[] {
    return value
        .split('\n')
        .map((v) => v.trim())
        .filter((v) => v !== '');
}

/** Whether the value is an answer the item takes. */
export function fits(item: Item, value: string): boolean {
    switch (item.kind) {
        case 'Check':
            return value === done;
        case 'YesNo':
            return value === 'yes' || value === 'no';
        case 'Number':
            return decimal.test(value);
        case 'Count':
            return /^\d+$/.test(value);
        case 'Repeat': {
            const rows = whole(value);
            return rows !== null && rows <= BigInt(maxInstances);
        }
        case 'Group':
        case 'Damages':
        case 'Photo':
            return false;
        case 'Text':
        case 'Scan':
            return value.trim() !== '' && problems(item, value).length === 0;
        case 'Date':
            return day.test(value) && !Number.isNaN(Date.parse(`${value}T00:00:00Z`));
        case 'OneOf':
            return item.options.includes(value);
        case 'ManyOf': {
            const chosen = many(value);
            return (
                chosen.length > 0 &&
                chosen.every((c) => item.options.includes(c)) &&
                new Set(chosen).size === chosen.length
            );
        }
    }
}

/**
 * Whether an answer replaces a saved one that differs in its value or its note, so it needs a reason (decision W-19); a
 * repeat's rows growing replace nothing. Mirrors ChecklistAnswers.Overwrites.
 */
export function overwrites(item: Item, saved: Given | undefined, value: string, note: string | null): boolean {
    if (saved === undefined || (saved.value === value && saved.note === note)) return false;
    const whole = /^\d+$/;
    const growing =
        item.kind === 'Repeat' &&
        whole.test(saved.value) &&
        whole.test(value) &&
        Number(value) > Number(saved.value) &&
        saved.note === note;
    return !growing;
}

/** Whether a fitting answer is outside what the item expects. */
export function deviates(item: Item, value: string, day?: string): boolean {
    if (!fits(item, value)) return false;
    switch (item.kind) {
        case 'Number':
        case 'Count': {
            const n = Number(value);
            return (item.min !== undefined && n < item.min) || (item.max !== undefined && n > item.max);
        }
        case 'YesNo':
        case 'OneOf':
            return item.expect.length > 0 && !item.expect.includes(value);
        case 'Text':
        case 'Scan':
            return (
                (item.format?.expected === true && !matches(item.format, value)) ||
                (item.list?.expected === true && !inList(item.list, value))
            );
        case 'Date': {
            const from = bound(item.from, day);
            const to = bound(item.to, day);
            return (from !== undefined && value < from) || (to !== undefined && value > to);
        }
        default:
            return false;
    }
}

function bound(written: string | undefined, day: string | undefined): string | undefined {
    if (written === undefined) return undefined;
    if (written.startsWith('t')) return day === undefined ? undefined : dayBound(written, day);
    return written;
}

// a bound without the run's day, as an admin reads it: "the run’s day + 14 days"
function relative(bound: string): string {
    if (!bound.startsWith('today')) return bound;
    const days = Number(bound.slice(5) || '0');
    if (days === 0) return 'the run’s day';
    const n = Math.abs(days);
    return `the run’s day ${days > 0 ? '+' : '−'} ${n} day${n === 1 ? '' : 's'}`;
}

/** A date range's bound as a day (yyyy-mm-dd): `today`, `today+14`, `today-1` from the run's day, or a day as written. */
export function dayBound(written: string, day: string): string {
    if (!written.startsWith('today')) return written;
    const date = new Date(`${day}T00:00:00Z`);
    date.setUTCDate(date.getUTCDate() + (written.length > 5 ? Number(written.slice(5)) : 0));
    return date.toISOString().slice(0, 10);
}

/** The warehouse's time zone, in which a run's day is counted (ChecklistAnswers.Zone). */
export const zone = 'Europe/Berlin';

/** The run's day (yyyy-mm-dd): the day it was started on, in the warehouse's time zone (ChecklistAnswers.DayOf). */
export function dayOf(startedAt: string): string {
    return new Intl.DateTimeFormat('en-CA', {
        timeZone: zone,
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
    }).format(new Date(startedAt));
}

/** The answer key a `same as` question is compared with, in the same instances as far as that question is in them. */
export function sameAsKey(definition: Definition, key: string): string | undefined {
    const parts = key.split('.');
    const item = allItems(definition).find((i) => i.key === parts[parts.length - 1]);
    if (item?.sameAs === undefined) return undefined;
    const depth = scopes(definition).get(item.sameAs)?.length ?? 0;
    return [...parts.slice(0, depth * 2), item.sameAs].join('.');
}

/**
 * The key of the other answer of a `same as` pair that was given earlier and differs, or undefined
 * (ChecklistAnswers.DiffersFrom): the pair's second answer is the deviation, whichever comes second.
 */
export function differsFrom(
    definition: Definition,
    answers: ReadonlyMap<string, Given>,
    key: string,
    value: string,
): string | undefined {
    const parts = key.split('.');
    const item = allItems(definition).find((i) => i.key === parts[parts.length - 1]);
    if (item === undefined) return undefined;
    const mine = sameAsKey(definition, key);
    for (const [other, given] of answers) {
        if (other === key) return undefined;
        if ((other === mine || sameAsKey(definition, other) === key) && !same(item, given.value, value)) return other;
    }
    return undefined;
}

function same(item: Item, a: string, b: string): boolean {
    return (item.kind === 'Number' || item.kind === 'Count') && decimal.test(a.trim()) && decimal.test(b.trim())
        ? Number(a) === Number(b)
        : a.trim().toLowerCase() === b.trim().toLowerCase();
}

const compiled = new Map<string, RegExp>();

/** Whether a text is in a format: the whole text without its surrounding spaces, case ignored (TextChecks.Matches). */
export function matches(format: Format, value: string): boolean {
    let regex = compiled.get(format.pattern);
    if (regex === undefined) {
        regex = new RegExp(`^(?:${format.pattern})$`, 'iu');
        compiled.set(format.pattern, regex);
    }
    return regex.test(value.trim());
}

/** A text's check that refuses it (TextChecks.Problems): length, digits, capitals, check, format. */
export type Problem = 'length' | 'digits' | 'capitals' | 'check' | 'format' | 'list';

/** A question's value list (ValueList): its name, whether it is only expected, and the values a run copied in. */
export interface ValueList {
    name: string;
    expected?: boolean;
    values?: string[];
}

/** Whether the answer is one of the list's values, case and spaces ignored; any is while no values are copied in (TextChecks.InList). */
export function inList(list: ValueList, value: string): boolean {
    const text = value.trim().toLowerCase();
    return list.values === undefined || list.values.some((v) => v.toLowerCase() === text);
}

/** The item with its list's values copied in, as a run will have them (ValueListsText.WithValues). */
export function withValues(item: Item, lists: NamedList[]): Item {
    const found = item.list && lists.find((l) => l.name.toLowerCase() === item.list?.name.toLowerCase());
    return found && item.list ? { ...item, list: { ...item.list, values: found.values } } : item;
}

/** One value list of the warehouse's lists (NamedList). */
export interface NamedList {
    name: string;
    values: string[];
}

/**
 * Reads the value lists' text (ValueListsText.Read): `# Carriers` starts a list, every line after it is one value; empty lines
 * and `//` lines are skipped. The first mistake comes with its line.
 */
export function readLists(source: string): { lists: NamedList[]; mistake: string | null } {
    const lists: (NamedList & { line: number })[] = [];
    const mistake = (line: number, text: string) => ({ lists: [], mistake: `Line ${line}: ${text}` });
    let number = 0;
    for (const raw of source.split('\n')) {
        number++;
        const line = raw.trim();
        if (line === '' || line.startsWith('//')) continue;
        const last = lists[lists.length - 1];
        if (line.startsWith('#')) {
            const name = line.replace(/^#+/, '').trim();
            if (name === '') return mistake(number, "say the list's name: # Carriers.");
            if (lists.some((l) => l.name.toLowerCase() === name.toLowerCase()))
                return mistake(number, `the list ${name} is there already; a name is used once.`);
            if (last?.values.length === 0) return mistake(last.line, `the list ${last.name} has no values.`);
            lists.push({ name, values: [], line: number });
            continue;
        }
        if (!last) return mistake(number, "a value comes after a list's name: # Carriers, then one carrier per line.");
        if (!last.values.some((v) => v.toLowerCase() === line.toLowerCase())) last.values.push(line);
    }
    const last = lists[lists.length - 1];
    if (last?.values.length === 0) return mistake(last.line, `the list ${last.name} has no values.`);
    return { lists: lists.map(({ name, values }) => ({ name, values })), mistake: null };
}

/** What a text or a scan doesn't meet of the checks that refuse an answer; none when it fits. */
export function problems(item: Item, value: string): Problem[] {
    const found: Problem[] = [];
    const text = value.trim();
    const length = [...new Intl.Segmenter().segment(text)].length;
    if ((item.min !== undefined && length < item.min) || (item.max !== undefined && length > item.max))
        found.push('length');
    if (item.digits && !/^[0-9]*$/.test(text)) found.push('digits');
    if (item.capitals && /\p{Ll}/u.test(text)) found.push('capitals');
    if (item.check !== undefined && !checkDigitHolds(item.check, text)) found.push('check');
    if (item.format !== undefined && !item.format.expected && !matches(item.format, text)) found.push('format');
    if (item.list !== undefined && !item.list.expected && !inList(item.list, text)) found.push('list');
    return found;
}

/** Whether a text's check digit is right, spaces left out (TextChecks.CheckDigitHolds). */
export function checkDigitHolds(check: 'gs1' | 'iso6346' | 'iban', value: string): boolean {
    const text = value.replaceAll(' ', '').toUpperCase();
    switch (check) {
        case 'gs1': {
            if (![8, 12, 13, 14, 17, 18].includes(text.length) || !/^[0-9]+$/.test(text)) return false;
            let sum = 0;
            for (let i = text.length - 2; i >= 0; i--)
                sum += Number(text[i]) * ((text.length - 2 - i) % 2 === 0 ? 3 : 1);
            return (10 - (sum % 10)) % 10 === Number(text[text.length - 1]);
        }
        case 'iso6346': {
            if (!/^[A-Z]{3}[UJZ][0-9]{7}$/.test(text)) return false;
            let sum = 0;
            for (let i = 0; i < 10; i++) {
                const c = text.charCodeAt(i);
                let v = c <= 57 ? c - 48 : 10 + (c - 65);
                if (c > 57 && v > 10) v += Math.floor((v - 1) / 10);
                sum += v * 2 ** i;
            }
            return (sum % 11) % 10 === Number(text[10]);
        }
        case 'iban': {
            if (text.length < 15 || text.length > 34 || !/^[A-Z]{2}[0-9]{2}[A-Z0-9]+$/.test(text)) return false;
            let rest = 0;
            for (const c of text.slice(4) + text.slice(0, 4)) {
                const digits = /[0-9]/.test(c) ? c : String(c.charCodeAt(0) - 55);
                for (const d of digits) rest = (rest * 10 + Number(d)) % 97;
            }
            return rest === 1;
        }
    }
}

/** The items that show for the answers, each with its answer key, depth first. */
export function showing(definition: Definition, answers: ReadonlyMap<string, Given>): Asked[] {
    return definition.sections.flatMap((s) => showingIn(definition, s, answers));
}

/** A line of a checklist as the phone and the views lay it out: a question (or group, or repeat), or an instance's heading. */
export type Row =
    { kind: 'asked'; id: string; asked: Asked } | { kind: 'heading'; id: string; instance: Instance; depth: number };

/** The items that show with a heading before the first item of each repeat's instance ("Pallet 3"), as the PDF has them. */
export function rows(asked: readonly Asked[]): Row[] {
    const out: Row[] = [];
    const depths = new Map<string, number>();
    let last: Instance[] = [];
    for (const entry of asked) {
        let same = 0;
        while (
            same < last.length &&
            same < entry.instances.length &&
            last[same]?.repeat === entry.instances[same]?.repeat &&
            last[same]?.id === entry.instances[same]?.id
        )
            same++;
        entry.instances.slice(same).forEach((instance, i) => {
            const prefix = keyIn('', entry.instances.slice(0, same + i + 1));
            out.push({ kind: 'heading', id: `#${prefix}`, instance, depth: depths.get(instance.repeat) ?? 0 });
        });
        last = entry.instances;
        if (entry.item.kind === 'Repeat') depths.set(entry.item.key, entry.depth);
        out.push({ kind: 'asked', id: entry.key, asked: entry });
    }
    return out;
}

/** The most photos a photo question takes (ChecklistAnswers.MaxPhotos). */
export const maxPhotos = 20;

/** Whether a photo question has its photos: none for an optional one, else at least its least (1 by default). */
export function enoughPhotos(item: Item, count: number): boolean {
    return (count === 0 && item.optional) || count >= (item.min ?? 1);
}

/** The photos a photo question takes at most. */
export function mostPhotos(item: Item): number {
    return item.max ?? maxPhotos;
}

/** The photos of each answer key, oldest first (`Run.photos`). */
export function photosByKey<T extends string>(photos: readonly { photo: T; item: string }[]): Map<string, T[]> {
    const byKey = new Map<string, T[]>();
    for (const p of photos) byKey.set(p.item, [...(byKey.get(p.item) ?? []), p.photo]);
    return byKey;
}

/** How many photos each answer key holds (`Run.photos`). */
export function photoCounts(photos: readonly { item: string }[]): Map<string, number> {
    const counts = new Map<string, number>();
    for (const p of photos) counts.set(p.item, (counts.get(p.item) ?? 0) + 1);
    return counts;
}

/**
 * What still keeps a run from completing: required questions without an answer (a photo question without its photos),
 * deviations without a note.
 */
export function open(
    definition: Definition,
    answers: ReadonlyMap<string, Given>,
    photos: ReadonlyMap<string, number> = new Map(),
    day?: string,
): { missing: Asked[]; unexplained: Asked[] } {
    const missing: Asked[] = [];
    const unexplained: Asked[] = [];
    for (const asked of showing(definition, answers)) {
        // a group has no answer, and a repeat's rows may be none
        if (asked.item.kind === 'Group' || asked.item.kind === 'Repeat') continue;
        if (asked.item.kind === 'Photo') {
            if (!enoughPhotos(asked.item, photos.get(asked.key) ?? 0)) missing.push(asked);
            continue;
        }
        const answer = answers.get(asked.key);
        if (!answer) {
            if (!asked.item.optional) missing.push(asked);
        } else if (deviatesAt(definition, answers, asked.key, asked.item, answer.value, day) && !answer.note) {
            unexplained.push(asked);
        }
    }
    return { missing, unexplained };
}

/**
 * The answer key of an earlier instance that gave a unique question's answer already (pallet.2.sscc), or undefined
 * (ChecklistAnswers.DuplicateOf): earlier is before the key in the answers' order, or any for an answer not given yet. Text
 * compares without case and surrounding spaces, a number by its value.
 */
export function duplicateOf(
    definition: Definition,
    answers: ReadonlyMap<string, Given>,
    key: string,
    value: string,
): string | undefined {
    const parts = key.split('.');
    const item = allItems(definition).find((i) => i.key === parts[parts.length - 1]);
    if (!item?.unique || parts.length === 1) return undefined;
    const same = (a: string, b: string): boolean =>
        (item.kind === 'Number' || item.kind === 'Count') && decimal.test(a.trim()) && decimal.test(b.trim())
            ? Number(a) === Number(b)
            : a.trim().toLowerCase() === b.trim().toLowerCase();
    for (const [other, given] of answers) {
        if (other === key) return undefined;
        if (other.split('.').length === parts.length && other.endsWith(`.${item.key}`) && same(given.value, value))
            return other;
    }
    return undefined;
}

/** Whether an answer deviates: from what its item expects, or as a unique question's earlier answer. */
export function deviatesAt(
    definition: Definition,
    answers: ReadonlyMap<string, Given>,
    key: string,
    item: Item,
    value: string,
    day?: string,
): boolean {
    return (
        deviates(item, value, day) ||
        (fits(item, value) &&
            (duplicateOf(definition, answers, key, value) !== undefined ||
                differsFrom(definition, answers, key, value) !== undefined))
    );
}

/** What an item expects, as text ("2 to 8 °C", "at least the known Mileage"), or null. */
export function expected(item: Item, day?: string): string | null {
    const parts = [written(item, day), ...(item.compare ?? []).map(compared)].filter((p) => p !== null);
    return parts.length > 0 ? parts.join(', ') : null;
}

function compared({ relation, field, by = 0 }: KnownRule): string {
    const how = { AtLeast: 'at least the', AtMost: 'at most the', Same: 'the' }[relation];
    return `${how} known ${field}${by === 0 ? '' : ` ${by < 0 ? '−' : '+'} ${Math.abs(by)}`}`;
}

function written(item: Item, day?: string): string | null {
    const unit = item.unit ? ` ${item.unit}` : '';
    if (item.kind === 'Number' || item.kind === 'Count') {
        if (item.min !== undefined && item.max !== undefined) return `${item.min} to ${item.max}${unit}`;
        if (item.min !== undefined) return `at least ${item.min}${unit}`;
        if (item.max !== undefined) return `at most ${item.max}${unit}`;
        return null;
    }
    if ((item.kind === 'YesNo' || item.kind === 'OneOf') && item.expect.length > 0) return item.expect.join(' or ');
    if (item.format?.expected) return formatText(item.format);
    if (item.list?.expected) return `a value of ${item.list.name}`;
    if (item.kind === 'Date' && (item.from !== undefined || item.to !== undefined)) {
        const days = (b: string | undefined): string | undefined =>
            b === undefined ? undefined : day === undefined ? relative(b) : dayBound(b, day);
        const from = days(item.from);
        const to = days(item.to);
        if (from !== undefined && to !== undefined) return `${from} to ${to}`;
        return from !== undefined ? `${from} or later` : `${to ?? ''} or earlier`;
    }
    return null;
}

/** A format as a worker reads it: `like AA-9999 or AAA-999`, or what the pattern means. */
export function formatText(format: Format): string {
    if (format.kind === 'Exactly') return format.written.join(' or ');
    return format.kind === 'Like' ? `like ${format.written.join(' or ')}` : (format.description ?? format.pattern);
}

const checkNames = { gs1: 'GS1', iso6346: 'ISO 6346', iban: 'IBAN' } as const;

/** What a text or a scan must be to be saved, as a worker reads it; empty when anything goes. Capitals are written for them. */
export function textRules(item: Item): string[] {
    if (item.kind !== 'Text' && item.kind !== 'Scan') return [];
    const rules: string[] = [];
    if (item.format && !item.format.expected) rules.push(formatText(item.format));
    if (item.kind === 'Text') {
        if (item.min !== undefined && item.min === item.max) rules.push(`exactly ${item.min} characters`);
        else if (item.min !== undefined && item.max !== undefined) rules.push(`${item.min} to ${item.max} characters`);
        else if (item.min !== undefined) rules.push(`at least ${item.min} characters`);
        else if (item.max !== undefined) rules.push(`at most ${item.max} characters`);
    }
    if (item.list && !item.list.expected) rules.push(`a value of ${item.list.name}`);
    if (item.digits) rules.push('digits only');
    if (item.check) rules.push(`a valid ${checkNames[item.check]} check digit`);
    return rules;
}

/** An answer as a person reads it. */
export function shown(item: Item, value: string): string {
    switch (item.kind) {
        case 'Check':
            return 'Done';
        case 'YesNo':
            return value === 'yes' ? 'Yes' : 'No';
        case 'Number':
            return item.unit ? `${value} ${item.unit}` : value;
        case 'ManyOf':
            return many(value).join(', ');
        default:
            return value;
    }
}

/** A number as a phone's keyboard may write it ("4,5") in the API's form ("4.5"); null when it is no number. */
export function normalizeNumber(text: string): string | null {
    const value = text.trim().replace(',', '.');
    return decimal.test(value) ? value : null;
}

// the names a person reads for a scan's barcode formats (ScanFormats.Name on the server)
const formatNames: Record<string, string> = {
    qr_code: 'QR code',
    data_matrix: 'Data Matrix',
    code_128: 'Code 128',
    code_39: 'Code 39',
    code_93: 'Code 93',
    codabar: 'Codabar',
    ean_13: 'EAN-13',
    ean_8: 'EAN-8',
    itf: 'ITF',
    pdf417: 'PDF417',
    upc_a: 'UPC-A',
    upc_e: 'UPC-E',
    aztec: 'Aztec',
};

/** What a question offers, as the preview lists it: a choice's options, or a scan's barcode formats by their names. */
export function offered(item: Item): string[] {
    return item.kind === 'Scan' ? item.options.map((f) => formatNames[f] ?? f) : item.options;
}

export { normalizeDate, type Split, type SplitPart, type SplitFormat } from './codes';

/** One answer a split scan gives. */
export interface Filled {
    /** The answer key, in the scan's own instance (pallet.3.sscc). */
    key: string;
    item: Item;
    value: string;
}

/** Why a code can't be split: how the code holds its values, or a value its question doesn't take. */
export type SplitError = ReadError | { kind: 'part'; label: string; part: string };

// a part in the form its question takes, or null when it takes none
function partValue(item: Item, part: string): string | null {
    const text = part.trim();
    switch (item.kind) {
        case 'Number':
            return normalizeNumber(text);
        case 'Count':
            return /^\d+$/.test(text) ? text.replace(/^0+(?=\d)/, '') : null;
        case 'Date':
            return normalizeDate(text);
        case 'YesNo':
            return /^(yes|no)$/i.test(text) ? text.toLowerCase() : null;
        case 'OneOf':
            return item.options.find((o) => o.toLowerCase() === text.toLowerCase()) ?? null;
        default:
            return text;
    }
}

/**
 * The answers a scanned code gives its split's questions, in the scan's own instance of a repeat: an empty part leaves its
 * question unanswered, and a part outside what its question expects is left for the worker (`left`), as a deviation needs
 * a note. The server checks each answer as it checks any other.
 */
export function splitCode(
    definition: Definition,
    scanKey: string,
    split: Split,
    code: string,
): { ok: true; filled: Filled[]; left: Filled[] } | { ok: false; error: SplitError } {
    const read = readCode(split, code);
    if (!read.ok) return read;
    const prefix = scanKey.split('.').slice(0, -1);
    const items = new Map(allItems(definition).map((i) => [i.key, i]));
    const filled: Filled[] = [];
    const left: Filled[] = [];
    for (const [index, target] of split.into.entries()) {
        const part = read.values[index] ?? '';
        const item = target.key === undefined ? undefined : items.get(target.key);
        if (item === undefined || part.trim() === '') continue;
        const value = partValue(item, part);
        if (value === null || !fits(item, value))
            return { ok: false, error: { kind: 'part', label: item.label, part } };
        const answer = { key: [...prefix, item.key].join('.'), item, value };
        if (deviates(item, value)) left.push(answer);
        else filled.push(answer);
    }
    return { ok: true, filled, left };
}
