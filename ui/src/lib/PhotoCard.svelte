<!--
  @component
  A photo question as a worker answers it on a phone: the photos taken so far (through signed links), each with "Remove",
  and Tarol's PhotoInput for the next one, until the question has its most. A photo is sent as soon as it is taken, scaled
  down in the browser; the server stores it encrypted and decides whether the question takes it.
-->
<script lang="ts">
    import { Button, getMessages, PhotoInput } from '@clorat/tarol-design';
    import { getTarol } from '@clorat/tarol-svelte';
    import { tarol, type RunPhotoId } from './api';
    import { enoughPhotos, mostPhotos, type Item } from './checklist';

    const {
        item,
        answerKey = item.key,
        photos,
        disabled = false,
        pending = false,
        error,
        onadd,
        onremove,
    }: {
        item: Item;
        /** Where its photos are kept: `pallet.3.photo-of-the-damage` in a repeat's instance; the item's key otherwise. */
        answerKey?: string;
        /** The ids of the photos it holds, oldest first. */
        photos: readonly RunPhotoId[];
        disabled?: boolean;
        pending?: boolean;
        error?: string | undefined;
        onadd: (photo: Blob) => Promise<void>;
        onremove: (photo: RunPhotoId) => void;
    } = $props();
    const t = getMessages();
    const api = tarol(getTarol().client);

    let next = $state<Blob | null>(null);
    // signed links by photo id; a link expires after minutes, so the card asks again when it is shown anew
    let links = $state<Record<string, string>>({});

    $effect(() => {
        for (const id of photos) {
            if (links[id]) continue;
            void api.files.runPhotoDetailsPhoto({ runPhoto: id }).then((r) => {
                if (r.ok) links = { ...links, [id]: r.value.url };
            });
        }
    });

    const enough = $derived(enoughPhotos(item, photos.length));
    const full = $derived(photos.length >= mostPhotos(item));
    const least = $derived(item.optional ? 0 : (item.min ?? 1));

    async function taken(photo: Blob | null): Promise<void> {
        if (!photo) return;
        await onadd(photo);
        next = null;
    }
</script>

<article class="item" class:done={enough && photos.length > 0} id={`item-${answerKey}`} aria-busy={pending}>
    <header>
        <h3>
            {item.label}
            {#if item.optional}<span class="optional">({t('run.optional')})</span>{/if}
        </h3>
        {#if enough && photos.length > 0}<span class="check" aria-hidden="true">✓</span>{/if}
    </header>
    <p class="hint">
        {item.max === undefined
            ? t('run.photosLeast', { count: photos.length, least })
            : t('run.photosRange', { count: photos.length, least, most: item.max })}
    </p>
    {#if item.hint}<p class="hint">{item.hint}</p>{/if}
    {#if photos.length > 0}
        <ul class="photos">
            {#each photos as id, index (id)}
                <li>
                    {#if links[id]}
                        <img src={links[id]} alt={t('run.photoNumber', { label: item.label, number: index + 1 })} />
                    {:else}
                        <span class="placeholder" aria-hidden="true"></span>
                    {/if}
                    <Button
                        variant="secondary"
                        {disabled}
                        onclick={() => {
                            onremove(id);
                        }}
                    >
                        {t('run.removePhoto')}
                    </Button>
                </li>
            {/each}
        </ul>
    {/if}
    {#if !full}
        <PhotoInput
            label={photos.length === 0 ? t('run.photo') : t('run.anotherPhoto')}
            bind:value={next}
            maxSide={1600}
            compact
            {disabled}
            onchange={(photo) => void taken(photo)}
        />
    {/if}
    {#if error}<p class="error" role="alert">{error}</p>{/if}
</article>

<style>
    .item {
        border: 1px solid var(--t-color-border);
        border-left: 4px solid var(--t-color-border);
        border-radius: 8px;
        padding: 0.75rem 0.9rem;
        background: var(--t-color-bg);
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
    }
    .item.done {
        border-left-color: var(--t-color-success);
    }
    header {
        display: flex;
        justify-content: space-between;
        gap: 0.5rem;
    }
    h3 {
        margin: 0;
        font-size: 1.05rem;
        font-weight: 600;
        line-height: 1.3;
    }
    .optional {
        font-weight: 400;
        color: var(--t-color-fg-muted);
        font-size: 0.9rem;
    }
    .check {
        color: var(--t-color-success);
        font-size: 1.2rem;
    }
    .hint {
        margin: 0;
        font-size: 0.9rem;
        color: var(--t-color-fg-muted);
    }
    .photos {
        list-style: none;
        margin: 0;
        padding: 0;
        display: grid;
        grid-template-columns: repeat(auto-fill, minmax(8rem, 1fr));
        gap: 0.6rem;
    }
    .photos li {
        display: flex;
        flex-direction: column;
        gap: 0.3rem;
    }
    .photos img,
    .placeholder {
        display: block;
        inline-size: 100%;
        aspect-ratio: 4 / 3;
        object-fit: cover;
        border-radius: 6px;
        background: var(--t-color-bg-muted);
    }
    .error {
        margin: 0;
        color: var(--t-color-danger);
    }
</style>
