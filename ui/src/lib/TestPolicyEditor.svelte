<!--
  @component
  IT's setting (W-45): how many completed test runs a version of a checklist needs before somebody can release it. One number
  for the whole warehouse; it also counts for the versions in test now.
-->
<script lang="ts">
    import { Button, getMessages, getToasts, Spinner, TextField } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type TestPolicyView } from './api';

    const t = getMessages();
    const toasts = getToasts();
    const policy = query<TestPolicyView>(() => requests.testPolicyView());
    const save = action(requests.setRequiredTestRuns);

    let typed = $state<string | null>(null);
    const saved = $derived(policy.value?.requiredTestRuns ?? 0);
    const text = $derived(typed ?? (saved > 0 ? String(saved) : ''));
    const valid = $derived(/^\d{1,2}$/.test(text.trim()) && Number(text) >= 1 && Number(text) <= 20);

    async function store(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        if (!valid) return;
        const result = await save.run({ requiredTestRuns: Number(text) });
        if (result?.ok) {
            toasts.show(t('policy.saved'), { kind: 'success' });
            await policy.refresh();
            typed = null;
        }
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
        {#if save.code}<p class="error" role="alert">{t(save.code)}</p>{/if}
        <div>
            <Button type="submit" loading={save.pending} disabled={!valid || Number(text) === saved}>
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
    .error {
        color: var(--t-color-danger);
    }
</style>
