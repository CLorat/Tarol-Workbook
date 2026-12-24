// Reading the values a scanned code holds, as a split names them (Split on the server, docs/checklist-language.md).
import gs1Table from './gs1.json';

/** How a code holds its values (SplitFormat on the server). */
export type SplitFormat = 'Separated' | 'Pairs' | 'Gs1' | 'DataIdentifiers' | 'Json' | 'Url' | 'Positions';

/** A value a split reads and the question it answers. */
export interface SplitPart {
    /** The question's key; missing for a part left out (-). */
    key?: string;
    /** Where the value is: a GS1 AI, a data identifier, a name, a JSON path, a URL parameter or positions. */
    tag?: string;
}

/** How a scan fills other questions (Split on the server). */
export interface Split {
    format: SplitFormat;
    into: SplitPart[];
    separator?: string;
    pair?: string;
    /** Separated: the code may have more parts, left out. */
    rest?: boolean;
}

/** Why a code gives no values: the number of parts, a code not in the format, or none of the values named. */
export type ReadError =
    | { kind: 'parts'; expected: number; got: number; rest: boolean }
    | { kind: 'unreadable'; format: SplitFormat }
    | { kind: 'nothing'; format: SplitFormat };

interface Gs1Ai {
    ai: string;
    title: string;
    kind: 'Text' | 'Date' | 'Decimal' | 'Count';
    length: number;
    fixed: boolean;
}

const table = gs1Table as Gs1Ai[];
// the ASCII separators of ISO/IEC 15434 (read with string operations: a control character in a regular expression is
// easily mistaken for another)
const GS = '\u001d';
const RS = '\u001e';
const EOT = '\u0004';
const ENVELOPE = '[)>' + RS;

function withoutEnd(text: string): string {
    let end = text.length;
    while (end > 0 && (text[end - 1] === RS || text[end - 1] === EOT)) end--;
    return text.slice(0, end);
}

// [)>␞05␝…: the envelope's header, for the format it names (05 GS1, 06 data identifiers)
function withoutEnvelope(text: string, formats: string[]): string {
    if (!text.startsWith(ENVELOPE)) return text;
    const format = text.slice(ENVELOPE.length, ENVELOPE.length + 2);
    if (!formats.includes(format)) return text;
    const rest = text.slice(ENVELOPE.length + 2);
    return rest.startsWith(GS) ? rest.slice(1) : rest;
}

/** A date as a code may hold it (2027-03-01, 20270301, GS1's 270301, 01.03.2027) in the API's form; null otherwise. */
export function normalizeDate(text: string): string | null {
    const t = text.trim();
    let match: RegExpExecArray | null;
    let year: number, month: number, day: number;
    if ((match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(t)) ?? (match = /^(\d{4})(\d{2})(\d{2})$/.exec(t))) {
        [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
    } else if ((match = /^(\d{2})(\d{2})(\d{2})$/.exec(t))) {
        // GS1 YYMMDD: day 00 is the month's last day
        [year, month, day] = [2000 + Number(match[1]), Number(match[2]), Number(match[3])];
        if (day === 0) day = new Date(Date.UTC(year, month, 0)).getUTCDate();
    } else if ((match = /^(\d{1,2})\.(\d{1,2})\.(\d{4})$/.exec(t))) {
        [day, month, year] = [Number(match[1]), Number(match[2]), Number(match[3])];
    } else return null;
    const date = new Date(Date.UTC(year, month - 1, day));
    if (date.getUTCFullYear() !== year || date.getUTCMonth() !== month - 1 || date.getUTCDate() !== day) return null;
    return date.toISOString().slice(0, 10);
}

// the table's AI for the digits a code holds: 15, or 3102 for the family 310n
function aiOf(digits: string): Gs1Ai | undefined {
    return table.find(
        (a) => a.ai === digits || (a.ai.endsWith('n') && digits.length === 4 && a.ai === digits.slice(0, 3) + 'n'),
    );
}

// a GS1 value in the form a question takes: a date as 2027-03-31, a measure with its decimals, a count without zeros
function gs1Value(digits: string, raw: string): string {
    const ai = aiOf(digits);
    switch (ai?.kind) {
        case 'Date':
            return normalizeDate(raw) ?? raw;
        case 'Decimal': {
            const decimals = Number(digits[3]);
            if (!/^\d+$/.test(raw) || decimals > raw.length) return raw;
            const whole = raw.slice(0, raw.length - decimals).replace(/^0+(?=\d)/, '') || '0';
            return decimals === 0 ? whole : `${whole}.${raw.slice(raw.length - decimals)}`;
        }
        case 'Count':
            return raw.replace(/^0+(?=\d)/, '');
        default:
            return raw;
    }
}

// GS1 element strings: (01)…(10)…, raw with FNC1/GS and a symbology identifier (]d2, ]C1, ]Q3), in an ISO/IEC 15434
// envelope (format 05), or a GS1 Digital Link URL; null when the code is none of these
function readGs1(code: string): Map<string, string> | null {
    let text = code.trim();
    if (/^https?:\/\//i.test(text)) return readDigitalLink(text);
    text = withoutEnd(withoutEnvelope(text.replace(/\u241d|<GS>/gi, GS).replace(/\u241e|<RS>/gi, RS), ['05'])).replace(
        /^\][A-Za-z]\d/,
        '',
    );
    const values = new Map<string, string>();
    if (text.startsWith('(')) {
        let rest = text;
        while (rest.length > 0) {
            const match = /^\((\d{2,4})\)([^(]*)/.exec(rest);
            if (!match?.[1] || !aiOf(match[1])) return null;
            values.set(match[1], (match[2] ?? '').replaceAll(GS, '').trim());
            rest = rest.slice(match[0].length);
        }
        return values;
    }
    let at = 0;
    while (at < text.length) {
        if (text[at] === GS) {
            at++;
            continue;
        }
        const digits = [2, 3, 4].map((n) => text.slice(at, at + n)).find((d) => /^\d+$/.test(d) && aiOf(d));
        const ai = digits ? aiOf(digits) : undefined;
        if (!digits || !ai) return null;
        at += digits.length;
        let end: number;
        if (ai.fixed) {
            end = at + ai.length;
            if (end > text.length) return null;
        } else {
            end = text.indexOf(GS, at);
            if (end < 0) end = text.length;
        }
        values.set(digits, text.slice(at, end));
        at = end;
    }
    return values.size > 0 ? values : null;
}

// https://id.gs1.org/01/09506000134352/10/ABC?17=270331: the path's AI / value pairs, then numeric query parameters
function readDigitalLink(text: string): Map<string, string> | null {
    let url: URL;
    try {
        url = new URL(text);
    } catch {
        return null;
    }
    const values = new Map<string, string>();
    const segments = url.pathname.split('/').filter((s) => s.length > 0);
    for (let i = 0; i + 1 < segments.length; i++) {
        const digits = segments[i] ?? '';
        if (/^\d{2,4}$/.test(digits) && aiOf(digits)) {
            values.set(digits, decodeURIComponent(segments[i + 1] ?? ''));
            i++;
        }
    }
    for (const [name, value] of url.searchParams) if (/^\d{2,4}$/.test(name) && aiOf(name)) values.set(name, value);
    return values.size > 0 ? values : null;
}

// ANSI MH10.8.2 data identifiers: [)>␞06␝P123␝1T4711␝Q24␞␄, or the fields separated by GS without the envelope
function readIdentifiers(code: string): Map<string, string> {
    const text = withoutEnd(
        withoutEnvelope(
            code
                .trim()
                .replace(/\u241d|<GS>/gi, GS)
                .replace(/\u241e|<RS>/gi, RS),
            ['06', '12'],
        ),
    );
    const values = new Map<string, string>();
    for (const field of text.replaceAll(RS, GS).split(GS)) {
        const match = /^(\d{0,3}[A-Z])(.*)$/s.exec(field);
        if (match?.[1] && !values.has(match[1])) values.set(match[1], (match[2] ?? '').trim());
    }
    return values;
}

function caseless(map: Map<string, string>, name: string): string | undefined {
    if (map.has(name)) return map.get(name);
    const lower = name.toLowerCase();
    for (const [k, v] of map) if (k.toLowerCase() === lower) return v;
    return undefined;
}

// {"lot": {"number": "4711"}}: lot.number
function readJsonPath(root: unknown, path: string): string | undefined {
    let value: unknown = root;
    for (const name of path.split('.')) {
        if (typeof value !== 'object' || value === null || Array.isArray(value)) return undefined;
        const record = value as Record<string, unknown>;
        const key = name in record ? name : Object.keys(record).find((k) => k.toLowerCase() === name.toLowerCase());
        if (key === undefined) return undefined;
        value = record[key];
    }
    return typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean'
        ? String(value)
        : undefined;
}

/**
 * The values a scanned code holds for a split, one per part of `split.into` (undefined: not in the code). The values are as
 * the code holds them, except GS1's dates, measures and counts, which come in the form a question takes.
 */
export function readCode(
    split: Split,
    code: string,
): { ok: true; values: (string | undefined)[] } | { ok: false; error: ReadError } {
    const tags = split.into.map((p) => p.tag ?? '');
    let values: (string | undefined)[];
    switch (split.format) {
        case 'Separated': {
            const parts = code.split(split.separator ?? ';');
            const expected = split.into.length;
            if (split.rest ? parts.length < expected : parts.length !== expected)
                return { ok: false, error: { kind: 'parts', expected, got: parts.length, rest: split.rest ?? false } };
            return { ok: true, values: split.into.map((_, i) => parts[i]) };
        }
        case 'Pairs': {
            const map = new Map<string, string>();
            for (const part of code.split(split.separator ?? ';')) {
                const at = part.indexOf(split.pair ?? '=');
                if (at <= 0) continue;
                const name = part.slice(0, at).trim();
                if (!map.has(name)) map.set(name, part.slice(at + (split.pair ?? '=').length).trim());
            }
            values = tags.map((t) => caseless(map, t));
            break;
        }
        case 'Gs1': {
            const map = readGs1(code);
            if (map === null) return { ok: false, error: { kind: 'unreadable', format: 'Gs1' } };
            values = tags.map((t) => {
                const digits = t.endsWith('n')
                    ? [...map.keys()].find((k) => k.length === 4 && k.startsWith(t.slice(0, 3)))
                    : t;
                const raw = digits === undefined ? undefined : map.get(digits);
                return digits === undefined || raw === undefined ? undefined : gs1Value(digits, raw);
            });
            break;
        }
        case 'DataIdentifiers': {
            const map = readIdentifiers(code);
            values = tags.map((t) => map.get(t.toUpperCase()));
            break;
        }
        case 'Json': {
            let root: unknown;
            try {
                root = JSON.parse(code);
            } catch {
                return { ok: false, error: { kind: 'unreadable', format: 'Json' } };
            }
            if (typeof root !== 'object' || root === null)
                return { ok: false, error: { kind: 'unreadable', format: 'Json' } };
            values = tags.map((t) => readJsonPath(root, t));
            break;
        }
        case 'Url': {
            let url: URL;
            try {
                url = new URL(code.trim());
            } catch {
                return { ok: false, error: { kind: 'unreadable', format: 'Url' } };
            }
            values = tags.map((t) => caseless(new Map(url.searchParams), t));
            break;
        }
        case 'Positions': {
            values = tags.map((t) => {
                const [from, to] = t.split('-');
                const start = Number(from) - 1;
                if (start >= code.length) return undefined;
                const end = t.includes('-') ? (to ? Number(to) : code.length) : start + 1;
                return code.slice(start, end).trim();
            });
            break;
        }
    }
    if (values.every((v) => v === undefined || v === ''))
        return { ok: false, error: { kind: 'nothing', format: split.format } };
    return { ok: true, values };
}
