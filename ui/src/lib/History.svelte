<!--
  @component
  A checklist's history beside its fields (W-47), for admins: every change with its time, who made it ("Christoph via Claude"
  when it came through an AI assistant) and what it was, newest first. The reading, the paging and the states are
  Tarol-Svelte's; the text of a checklist is not repeated here, only that it was saved.
-->
<script lang="ts">
    import { batchLabels, ChangeHistory } from '@clorat/tarol-components';
    import { getMessages } from '@clorat/tarol-design';
    import { changeHistory, getTarol, query, type ChangedField } from '@clorat/tarol-svelte';
    import { limits, requests, type TarolAuditRow } from './api';
    import { assistantOf, shownFields, type AssistantName } from './history';

    const {
        id,
        locale,
        self,
    }: {
        id: string;
        locale: string;
        /** The signed-in person: named here even when their token doesn't say a name to the host. */
        self?: { readonly id: string; readonly name: string } | undefined;
    } = $props();

    const t = getMessages();
    const { client } = getTarol();
    const history = changeHistory<TarolAuditRow>(requests.tarolAudit, () => [id], { limits: limits.tarolAudit });
    const assistants = query<AssistantName[]>(() => ({ path: '/api/assistants' }));

    // the example data's actor, the person signed in, and everybody else from the users directory; an id stays an id
    const label = batchLabels(async (ids) => {
        const out: Record<string, string> = { Seed: t('history.seed') };
        if (self) out[self.id] = self.name;
        const people = ids.filter((i) => out[i] === undefined && i !== id);
        for (let from = 0; from < people.length; from += limits.tarolUsers.id.maxItems) {
            const { path, query: asked } = requests.tarolUsers({
                id: people.slice(from, from + limits.tarolUsers.id.maxItems),
            });
            const read = await client.read<{ items: { id: string; name: string }[] }>(
                path,
                asked ? { query: asked } : {},
            );
            if (read.ok) for (const person of read.value.items) out[person.id] = person.name;
        }
        return out;
    });

    function through(rows: readonly TarolAuditRow[]): string {
        const name = assistantOf(rows[0]?.client, assistants.value ?? []);
        if (name === undefined) return '';
        return ` ${name === null ? t('history.viaAssistant') : t('history.via', { name })}`;
    }

    // as on the generated pages: yyyy-mm-dd, a 24-hour clock
    const time = $derived(
        new Intl.DateTimeFormat(locale, { dateStyle: 'short', timeStyle: 'short', hourCycle: 'h23' }),
    );
    const text = (value: unknown): string =>
        value === null ? t('ui.historyNone') : typeof value === 'string' ? value : JSON.stringify(value);

    // a version is a new number, not a change of the earlier one
    function changed(field: ChangedField, created: boolean): string {
        const fresh = created || field.before === null || field.field.endsWith('Version');
        return fresh ? text(field.after) : t('history.from', { before: text(field.before), after: text(field.after) });
    }
</script>

<section class="history" aria-labelledby="history-title">
    <h2 id="history-title">{t('ui.history')}</h2>
    <ChangeHistory {history} {label} {locale}>
        {#snippet change(c, texts)}
            <p class="what">{texts.event}</p>
            <p class="who">
                {texts.actor}{through(c.rows as readonly TarolAuditRow[])},
                <time datetime={c.at}>{time.format(new Date(c.at))}</time>
            </p>
            {#each shownFields(c.fields) as field (field.field)}
                <p class="field">{texts.field(field.field)}: {changed(field, c.created)}</p>
            {/each}
        {/snippet}
    </ChangeHistory>
</section>

<style>
    h2 {
        margin: 0 0 0.75rem;
        font-size: 1.1rem;
    }
    p {
        margin: 0;
        overflow-wrap: anywhere;
    }
    .what {
        font-weight: 600;
    }
    .who {
        color: var(--t-color-fg-muted);
        font-size: 0.9rem;
    }
    .field {
        font-size: 0.9rem;
    }
</style>
