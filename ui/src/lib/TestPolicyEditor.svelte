<!--
  @component
  IT's setting (W-45): how many completed test runs a version of a checklist needs before somebody can release it, and whether a
  tester may be the one (W-46). For the whole warehouse; it also counts for the versions in test now.
-->
<script lang="ts">
    import { Button, Checkbox, getMessages, getToasts, Spinner, TextField } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type TestPolicyView } from './api';

    const t = getMessages();
    const toasts = getToasts();
    const policy = query<TestPolicyView>(() => requests.testPolicyView());
    const save = action(requests.setRequiredTestRuns);
    const allow = action(requests.setTesterMayRelease);

    let typed = $state<string | null>(null);
    let ticked = $state<boolean | null>(null);
    const allowed = $derived(policy.value?.testerMayRelease ?? false);
    const testers = $derived(ticked ?? allowed);
    const saved = $derived(policy.value?.requiredTestRuns ?? 0);
    const text = $derived(typed ?? (saved > 0 ? String(saved) : ''));
    const valid = $derived(/^\d{1,2}$/.test(text.trim()) && Number(text) >= 1 && Number(text) <= 20);

    const changed = $derived(Number(text) !== saved || testers !== allowed);

    async function store(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        if (!valid) return;
        const number = Number(text) === saved || (await save.run({ requiredTestRuns: Number(text) }))?.ok;
        const switched = testers === allowed || (await allow.run({ testerMayRelease: testers }))?.ok;
        await policy.refresh();
        if (number) typed = null;
        if (switched) ticked = null;
        if (number && switched) toasts.show(t('policy.saved'), { kind: 'success' });
    }
</script>

<form class="policy" onsubmit={(e) => void store(e)}>
    <h1>{t('policy.title')}</h1>
    <p>{t('policy.intro')}</p>
    {#if !policy.ready}
        <p><Spinner /> {t('app.loading')}</p>
    {:else}
        {#if saved === 0}<p role="note">{t('policy.missing')}</p>{/if}
        <TextField
            label={t('policy.label')}
            hint={t('policy.hint')}
            inputmode="numeric"
            bind:value={() => text, (v) => (typed = v)}
        />
        <Checkbox label={t('policy.testers')} bind:checked={() => testers, (v) => (ticked = v)} />
        <p class="hint">{t('policy.testersHint')}</p>
        {#each [save.code, allow.code].filter((c) => c !== undefined) as code (code)}<p class="error" role="alert">
                {t(code)}
            </p>{/each}
        <div>
            <Button type="submit" loading={save.pending || allow.pending} disabled={!valid || !changed}>
                {t('policy.save')}
            </Button>
        </div>
    {/if}
</form>

<style>
    .policy {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 32rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
    }
    p {
        margin: 0;
    }
    .hint {
        color: var(--t-color-fg-muted);
        font-size: var(--t-text-sm);
    }
    .error {
        color: var(--t-color-danger);
    }
</style>
