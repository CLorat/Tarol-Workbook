<!--
  @component
  A version in test and its release (W-45): how many test runs are completed and how many IT asks for, each test run with its
  summary and every answer, and Release once there are enough. The server decides: somebody who did a step of a test run is
  refused unless IT allows it (W-46), and so is a release that doesn't name every completed test run, as this page shows them.
-->
<script lang="ts">
    import { Button, getMessages, getToasts, Spinner } from '@clorat/tarol-design';
    import { action, query } from '@clorat/tarol-svelte';
    import { requests, type ChecklistDetails, type ChecklistId, type TestPolicyView } from './api';
    import TestRunCard from './TestRunCard.svelte';

    const { id, subject }: { id: string; subject: string | null } = $props();
    const t = getMessages();
    const toasts = getToasts();
    const checklist = $derived(id as ChecklistId);

    const details = query<ChecklistDetails>(() => requests.checklistDetails({ checklist }));
    const policy = query<TestPolicyView>(() => requests.testPolicyView());
    const release = action(requests.releaseVersion);

    const required = $derived(policy.value?.requiredTestRuns ?? 0);
    const runs = $derived(details.value?.testRuns ?? []);
    const enough = $derived(required > 0 && runs.length >= required);
    const tested = $derived(subject !== null && runs.some((r) => r.testers.includes(subject)));
    const barred = $derived(tested && policy.value?.testerMayRelease !== true);

    async function go(version: number): Promise<void> {
        const result = await release.run({ checklist, version, seen: runs.map((r) => r.run) });
        await details.refresh();
        if (result?.ok) {
            toasts.show(t('release.done', { version }), { kind: 'success' });
            location.hash = `#/checklists/${id}`;
        }
    }
</script>

{#if details.value && policy.ready}
    {@const d = details.value}
    <section class="release">
        <a href={`#/checklists/${d.id}`}>{t('editor.back')}</a>
        <h1>{t('release.title')}: {d.title}</h1>
        {#if !d.inTest}
            <p>{t('release.nothing')}</p>
        {:else}
            {@const version = d.lastVersion}
            <p class="meta">
                {t('release.version', { version })}
                {d.currentVersion > 0
                    ? t('release.workersUse', { version: d.currentVersion })
                    : t('release.workersWait')}
            </p>
            <p class="count" class:enough>
                {required > 0
                    ? t('release.count', { count: runs.length, required })
                    : t('release.noPolicy', { count: runs.length })}
            </p>
            {#if runs.length === 0}<p>{t('release.none')}</p>{/if}
            {#each runs as run (run.run)}<TestRunCard {run} />{/each}
            {#if barred}<p class="notice" role="note">{t('Checklist.TesterReleases')}</p>{/if}
            {#if release.code}<p class="error" role="alert">
                    {release.code === 'TestPolicy.NotFound'
                        ? t('release.noPolicy', { count: runs.length })
                        : t(release.code)}
                </p>{/if}
            <div>
                <Button disabled={!enough || barred} loading={release.pending} onclick={() => void go(version)}>
                    {t('release.go', { version })}
                </Button>
            </div>
        {/if}
    </section>
{:else if details.violation}
    <p role="alert">{t(details.violation.kind === 'error' ? details.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .release {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 52rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
    }
    p {
        margin: 0;
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
    .count {
        font-weight: 600;
        color: var(--t-color-warning);
    }
    .count.enough {
        color: var(--t-color-success);
    }
    .notice {
        padding: 0.75rem 1rem;
        border: 1px solid var(--t-color-border);
        border-radius: 8px;
    }
    .error {
        color: var(--t-color-danger);
    }
</style>
