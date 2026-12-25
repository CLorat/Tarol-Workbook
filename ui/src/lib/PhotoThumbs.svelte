<!--
  @component
  The photos of one photo question, read-only: each through a signed link (the link expires after minutes; the view asks for
  new ones when it is shown again). A tap opens the photo in full size.
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import { getTarol } from '@clorat/tarol-svelte';
    import { tarol, type RunPhotoId } from './api';

    const { photos, label }: { photos: readonly RunPhotoId[]; label: string } = $props();
    const t = getMessages();
    const api = tarol(getTarol().client);
    let links = $state<Record<string, string>>({});

    $effect(() => {
        for (const id of photos) {
            if (links[id]) continue;
            void api.files.runPhotoDetailsPhoto({ runPhoto: id }).then((r) => {
                if (r.ok) links = { ...links, [id]: r.value.url };
            });
        }
    });
</script>

{#if photos.length > 0}
    <ul class="thumbs">
        {#each photos as id, index (id)}
            <li>
                {#if links[id]}
                    <a href={links[id]} target="_blank" rel="noopener">
                        <img src={links[id]} alt={t('run.photoNumber', { label, number: index + 1 })} />
                    </a>
                {:else}
                    <span class="placeholder" aria-hidden="true"></span>
                {/if}
            </li>
        {/each}
    </ul>
{/if}

<style>
    .thumbs {
        list-style: none;
        margin: 0.3rem 0 0;
        padding: 0;
        display: flex;
        flex-wrap: wrap;
        gap: 0.4rem;
    }
    img,
    .placeholder {
        display: block;
        inline-size: 6rem;
        aspect-ratio: 4 / 3;
        object-fit: cover;
        border-radius: 6px;
        background: var(--t-color-bg-muted);
    }
</style>
