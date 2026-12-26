// What a checklist's history shows (W-47): which fields say something to a person, and which assistant a change came through.
import type { ChangedField } from '@clorat/tarol-svelte';

/** An assistant as the host names it (`/api/assistants`): what the store records for it, and its name. */
export interface AssistantName {
    readonly client: string;
    readonly name: string;
}

/** What the host records for a change through `/mcp`, before the client id (WorkbookHistory.Assistant). */
const assistant = 'mcp';

/**
 * The assistant a change came through: its name, `null` for one the host has no name for, `undefined` for a change made in
 * the app (or before the application was recorded).
 */
export function assistantOf(
    client: string | null | undefined,
    names: readonly AssistantName[],
): string | null | undefined {
    if (client !== assistant && !client?.startsWith(`${assistant}:`)) return undefined;
    return names.find((n) => n.client === client)?.name ?? null;
}

/**
 * The fields worth reading. The checklist's text and the definition made of it are whole documents, and the rest repeats
 * what the event says (when, by whom) or are ids.
 */
const readable: readonly string[] = [
    'title',
    'customer',
    'description',
    'candidateVersion',
    'currentVersion',
    'reference',
    'performedBy',
    'deviations',
];

/** The changed fields to show, in the order of {@link readable}: a value, or the one it had. */
export function shownFields(fields: readonly ChangedField[]): ChangedField[] {
    return readable
        .map((name) => fields.find((f) => f.field === name))
        .filter((f): f is ChangedField => f !== undefined && (f.before !== null || f.after !== null));
}
