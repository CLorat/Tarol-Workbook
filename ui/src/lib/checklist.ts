// A published checklist as the runner reads it (the run's `definition`, JSON the server's parser wrote) and what answers
// mean for it: the same rules as the server's ChecklistAnswers (net/Workbook/Language), so the phone shows what the server
// will decide. The server decides: it refuses an answer that doesn't fit and a run that isn't complete.

export type ItemKind = 'Check' | 'YesNo' | 'Number' | 'Count' | 'Text' | 'Date' | 'OneOf' | 'ManyOf';

export interface Condition {
    values: string[];
    deviation: boolean;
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
}

export interface Section {
    title: string;
    text?: string;
    items: Item[];
}

export interface Definition {
    sections: Section[];
}

export interface Diagnostic {
    line: number;
    message: string;
}

/** What the preview answers (POST /api/checklist-preview). */
export interface ParseResult {
    definition?: Definition;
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
        case 'Text':
            return value.trim() !== '';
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

/** Whether a fitting answer is outside what the item expects. */
export function deviates(item: Item, value: string): boolean {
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
        default:
            return false;
    }
}

/** Whether a child shows below its parent for the parent's answer. */
export function shows(parent: Item, child: Item, answers: ReadonlyMap<string, Given>): boolean {
    const answer = answers.get(parent.key);
    if (!child.when || !answer) return false;
    return child.when.values.includes(answer.value) || (child.when.deviation && deviates(parent, answer.value));
}

/** The items that show for the answers, depth first. */
export function showing(definition: Definition, answers: ReadonlyMap<string, Given>): Item[] {
    const out: Item[] = [];
    const walk = (item: Item): void => {
        out.push(item);
        item.children.filter((c) => shows(item, c, answers)).forEach(walk);
    };
    definition.sections.forEach((s) => {
        s.items.forEach(walk);
    });
    return out;
}

/** What still keeps a run from completing: required items without an answer, deviations without a note. */
export function open(
    definition: Definition,
    answers: ReadonlyMap<string, Given>,
): { missing: Item[]; unexplained: Item[] } {
    const missing: Item[] = [];
    const unexplained: Item[] = [];
    for (const item of showing(definition, answers)) {
        const answer = answers.get(item.key);
        if (!answer) {
            if (!item.optional) missing.push(item);
        } else if (deviates(item, answer.value) && !answer.note) {
            unexplained.push(item);
        }
    }
    return { missing, unexplained };
}

/** The range an item expects, as text ("2 to 8 °C"), or null. */
export function expected(item: Item): string | null {
    const unit = item.unit ? ` ${item.unit}` : '';
    if (item.kind === 'Number' || item.kind === 'Count') {
        if (item.min !== undefined && item.max !== undefined) return `${item.min} to ${item.max}${unit}`;
        if (item.min !== undefined) return `at least ${item.min}${unit}`;
        if (item.max !== undefined) return `at most ${item.max}${unit}`;
        return null;
    }
    if ((item.kind === 'YesNo' || item.kind === 'OneOf') && item.expect.length > 0) return item.expect.join(' or ');
    return null;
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
