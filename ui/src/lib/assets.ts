// Check assets (W-49): a type's fields and an asset's values as the pages use them. `problemOf` mirrors
// net/Workbook/Assets/AssetFields.cs, so a form says at each field what the server would refuse; both read the cases of
// fixtures/asset-values.json in their tests. The server decides.
import type { AssetField, FieldValue } from './api';
import { keyOf, matches, type Format } from './checklist';

/** What a form holds for one field: a text (also a date or a choice), a number, yes or no, or nothing. */
export type Entry = string | number | boolean | null;

/** What is wrong with a value; the model's ValueProblem without the three that only a hand-written request can cause. */
export type Problem = 'Fits' | 'Unused' | 'Kind' | 'Decimals' | 'Digits' | 'Limits' | 'Entry' | 'Written';

const mostDigits = 15;
const plain = new Intl.NumberFormat('en-US', { useGrouping: false, maximumFractionDigits: 20 });

export function problemOf(field: AssetField, value: FieldValue): Problem {
    if (field.retired) return 'Unused';
    const text = field.kind === 'FreeText' || field.kind === 'Choice';
    const number = field.kind === 'WholeNumber' || field.kind === 'DecimalNumber';
    if (
        (value.text !== null) !== text ||
        (value.number !== null) !== number ||
        (value.date !== null) !== (field.kind === 'CalendarDate') ||
        (value.flag !== null) !== (field.kind === 'YesNo')
    )
        return 'Kind';
    if (field.kind === 'Choice' && value.text !== null && !field.choices.includes(value.text)) return 'Entry';
    const format = formatOf(field);
    if (format && value.text !== null && !matches(format, value.text)) return 'Written';
    if (value.number === null) return 'Fits';
    if (field.kind === 'WholeNumber' && !Number.isInteger(value.number)) return 'Decimals';
    const digits = plain
        .format(Math.abs(value.number))
        .replace('.', '')
        .replace(/^0+|0+$/g, '');
    if (digits.length > mostDigits) return 'Digits';
    const low = field.min !== null && value.number < field.min;
    return low || (field.max !== null && value.number > field.max) ? 'Limits' : 'Fits';
}

/** How a field's text is written (W-53), as a checklist's `expect pattern` says it; none when any text goes. */
export function formatOf(field: AssetField): Format | undefined {
    if (field.kind !== 'FreeText' || field.pattern === null) return undefined;
    const format: Format = { kind: 'Pattern', written: [field.pattern], pattern: field.pattern, expected: true };
    if (field.meaning !== null) format.description = field.meaning;
    return format;
}

/** The backend's code for a problem, which has a text in the model's messages. */
export const codes: Readonly<Record<Exclude<Problem, 'Fits'>, string>> = {
    Unused: 'Asset.FieldNotUsed',
    Kind: 'Asset.WrongKind',
    Decimals: 'Asset.NotWhole',
    Digits: 'Asset.TooManyDigits',
    Limits: 'Asset.OutOfLimits',
    Entry: 'Asset.NotAChoice',
    Written: 'Asset.WrittenOtherwise',
};

/** What a stored value holds. */
export function entryOf(value: Omit<FieldValue, 'field'> | undefined): Entry {
    return value?.text ?? value?.number ?? value?.date ?? value?.flag ?? null;
}

/** The value to send for what a form holds; one without content empties the field. */
export function valueOf(field: AssetField, entry: Entry): FieldValue {
    const value: FieldValue = { field: field.key, text: null, number: null, date: null, flag: null };
    if (typeof entry === 'number') value.number = entry;
    else if (typeof entry === 'boolean') value.flag = entry;
    else if (field.kind === 'CalendarDate') value.date = entry === '' ? null : entry;
    else {
        const text = entry?.trim() ?? '';
        value.text = text === '' ? null : text;
    }
    return value;
}

/** The fields a form changed, as the save sends them: one it didn't touch isn't sent, so nobody else's change is undone. */
export function changesOf(
    fields: readonly AssetField[],
    stored: readonly FieldValue[],
    entries: Readonly<Record<string, Entry>>,
): FieldValue[] {
    return fields
        .filter((f) => f.key in entries)
        .map((f) => valueOf(f, entries[f.key] ?? null))
        .filter((v) => entryOf(v) !== entryOf(stored.find((s) => s.field === v.field)));
}

/** What somebody has to do about an asset: a required field that is empty, or a value its field no longer takes. */
export interface ToDo {
    field: AssetField;
    what: 'missing' | 'unfit';
}

export function toDos(fields: readonly AssetField[], values: readonly FieldValue[]): ToDo[] {
    return fields.flatMap((field): ToDo[] => {
        if (field.retired) return [];
        const value = values.find((v) => v.field === field.key);
        if (!value) return field.required ? [{ field, what: 'missing' }] : [];
        return problemOf(field, value) === 'Fits' ? [] : [{ field, what: 'unfit' }];
    });
}

/** A new field's key, made of its label, and another one when the type has it already. It starts with a letter, as the server asks. */
export function freshKey(label: string, fields: readonly AssetField[]): string {
    const made =
        keyOf(label)
            .replace(/^[^a-z]+/, '')
            .slice(0, 56)
            .replace(/-+$/, '') || 'field';
    const taken = new Set(fields.map((f) => f.key));
    let key = made;
    for (let n = 2; taken.has(key); n++) key = `${made}-${n}`;
    return key;
}

/** How a value is written: a number with its unit, yes or no in the app's words, a date as yyyy-mm-dd. */
export function written(
    field: Pick<AssetField, 'unit'> | undefined,
    value: Pick<FieldValue, 'text' | 'number' | 'date' | 'flag'>,
    words: { yes: string; no: string },
    locale: string,
): string {
    if (value.flag !== null) return value.flag ? words.yes : words.no;
    if (value.number === null) return value.text ?? value.date ?? '';
    const number = new Intl.NumberFormat(locale, { maximumFractionDigits: 15 }).format(value.number);
    return field?.unit ? `${number} ${field.unit}` : number;
}
