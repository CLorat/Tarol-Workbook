<!--
  @component
  The asset types (W-49), for admins: a name each, such as Trailer, and how many fields its assets have.
-->
<script lang="ts">
    import { Button, getMessages, Spinner, TextField } from '@clorat/tarol-design';
    import { action, list } from '@clorat/tarol-svelte';
    import { requests, type AssetTypesRow } from './api';

    const t = getMessages();
    const types = list<AssetTypesRow>(() => requests.assetTypes({ limit: 200 }));
    const define = action(requests.defineAssetType);
    let name = $state('');

    async function create(event: SubmitEvent): Promise<void> {
        event.preventDefault();
        const result = await define.run({ name: name.trim() });
        if (result?.ok) location.hash = `#/asset-types/${result.value.id}`;
    }
</script>

<section>
    <a href="#/assets">{t('assets.back')}</a>
    <h1>{t('assets.types')}</h1>
    <p class="meta">{t('assets.typesIntro')}</p>
    {#if !types.ready}
        <p><Spinner /> {t('app.loading')}</p>
    {:else}
        <ul>
            {#each types.items as type (type.id)}
                <li>
                    <a href={`#/asset-types/${type.id}`}>{type.name}</a>
                    <span class="meta">
                        {t('assets.fieldCount', { count: type.fields.filter((f) => !f.retired).length })}{type.state ===
                        'Retired'
                            ? ` · ${t('state.AssetType.Retired')}`
                            : ''}
                    </span>
                </li>
            {/each}
        </ul>
    {/if}
    <form onsubmit={(e) => void create(e)}>
        <TextField
            label={t('assets.newType')}
            hint={t('assets.newTypeHint')}
            bind:value={name}
            maxlength={80}
            error={define.code ? t(define.code) : undefined}
        />
        <div>
            <Button type="submit" loading={define.pending} disabled={!name.trim()}>{t('assets.createType')}</Button>
        </div>
    </form>
</section>

<style>
    section,
    form {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        max-width: 44rem;
    }
    h1 {
        font-size: 1.3rem;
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
        gap: 0.75rem;
        padding: 0.6rem 0;
        border-top: 1px solid var(--t-color-border);
    }
    .meta {
        color: var(--t-color-fg-muted);
    }
</style>
