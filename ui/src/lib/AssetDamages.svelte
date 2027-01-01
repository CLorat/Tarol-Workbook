<!--
  @component
  An asset's damages (W-52): the open ones with their photos and where they come from, the repaired ones folded away. A completed
  checklist notes them; an admin adds one, describes it anew, or says it is repaired or back.
-->
<script lang="ts">
    import { Button, Dialog, getMessages, TextField } from '@clorat/tarol-design';
    import { action } from '@clorat/tarol-svelte';
    import { requests, type AssetId, type Damage } from './api';
    import PhotoThumbs from './PhotoThumbs.svelte';

    const {
        asset,
        damages,
        editable,
        locale,
        onchange,
    }: {
        asset: AssetId;
        damages: readonly Damage[];
        editable: boolean;
        locale: string;
        onchange: () => Promise<void>;
    } = $props();
    const t = getMessages();
    const add = action(requests.addDamage);
    const correct = action(requests.correctDamage);
    const repair = action(requests.repairDamage);
    const reopen = action(requests.reopenDamage);

    const open = $derived(damages.filter((d) => !d.repaired));
    const repaired = $derived(damages.filter((d) => d.repaired));
    const day = $derived(new Intl.DateTimeFormat(locale, { dateStyle: 'short' }));

    let writing = $state(false);
    // the damage described anew; none for a new one
    let chosen = $state<number | null>(null);
    let what = $state('');
    const writer = $derived(chosen === null ? add : correct);

    function write(damage: Damage | null): void {
        chosen = damage?.number ?? null;
        what = damage?.what ?? '';
        add.reset();
        correct.reset();
        writing = true;
    }

    async function store(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        const text = what.trim();
        const result = await (chosen === null
            ? add.run({ asset, what: text })
            : correct.run({ asset, damage: chosen, what: text }));
        if (result?.ok) {
            await onchange();
            writing = false;
        }
    }

    async function turn(how: typeof repair | typeof reopen, damage: number): Promise<void> {
        const result = await how.run({ asset, damage, reason: null });
        if (result?.ok) await onchange();
    }
</script>

{#snippet row(damage: Damage)}
    <li>
        <span class="what">{t('damages.one', { number: damage.number, what: damage.what })}</span>
        <span class="meta">
            {t('damages.since', { day: day.format(new Date(damage.since)) })}
            {#if damage.run}
                <a href={`#/runs/${damage.run}/fill`}>
                    {t('assets.fromChecklist', { reference: damage.reference ?? '' })}
                </a>
            {/if}
        </span>
        <PhotoThumbs photos={damage.photos} label={t('damages.photos', { number: damage.number })} />
        {#if editable}
            <div class="buttons">
                {#if damage.repaired}
                    <Button variant="secondary" onclick={() => void turn(reopen, damage.number)}>
                        {t('command.ReopenDamage')}
                    </Button>
                {:else}
                    <Button variant="secondary" onclick={() => void turn(repair, damage.number)}>
                        {t('command.RepairDamage')}
                    </Button>
                    <Button
                        variant="ghost"
                        onclick={() => {
                            write(damage);
                        }}
                    >
                        {t('command.CorrectDamage')}
                    </Button>
                {/if}
            </div>
        {/if}
    </li>
{/snippet}

<section aria-labelledby="damages-title">
    <h2 id="damages-title">{t('field.Asset.damages')}</h2>
    {#if open.length > 0}
        <ul>
            {#each open as damage (damage.number)}{@render row(damage)}{/each}
        </ul>
    {:else}
        <p class="meta">{t('damages.none')}</p>
    {/if}
    {#if repaired.length > 0}
        <details>
            <summary>{t('damages.repaired', { count: repaired.length })}</summary>
            <ul>
                {#each repaired as damage (damage.number)}{@render row(damage)}{/each}
            </ul>
        </details>
    {/if}
    {#if repair.code ?? reopen.code}<p class="error" role="alert">{t(repair.code ?? reopen.code ?? '')}</p>{/if}
    {#if editable}
        <div>
            <Button
                variant="secondary"
                onclick={() => {
                    write(null);
                }}
            >
                {t('command.AddDamage')}
            </Button>
        </div>
    {/if}
</section>

<Dialog bind:open={writing} title={t(chosen === null ? 'command.AddDamage' : 'command.CorrectDamage')}>
    <form id="damage" onsubmit={(e) => void store(e)}>
        <TextField
            label={t('field.AddDamage.what')}
            bind:value={what}
            required
            maxlength={2000}
            error={writer.code ? t(writer.code) : undefined}
        />
    </form>
    {#snippet footer()}
        <Button variant="secondary" onclick={() => (writing = false)}>{t('assets.cancel')}</Button>
        <Button type="submit" form="damage" loading={writer.pending} disabled={!what.trim()}>
            {t('command.SaveAssetValues')}
        </Button>
    {/snippet}
</Dialog>

<style>
    section {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
    }
    h2 {
        font-size: 1rem;
        margin: 0;
    }
    p {
        margin: 0;
    }
    ul {
        list-style: none;
        margin: 0;
        padding: 0;
    }
    li {
        display: flex;
        flex-direction: column;
        gap: 0.25rem;
        padding: 0.5rem 0;
        border-top: 1px solid var(--t-color-border);
        overflow-wrap: anywhere;
    }
    .what {
        font-weight: 600;
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
    .buttons {
        display: flex;
        flex-wrap: wrap;
        gap: 0.5rem;
    }
    .error {
        color: var(--t-color-danger);
    }
</style>
