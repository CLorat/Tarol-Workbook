<!--
  @component
  Who is signed in with Entra ID, at the foot of the menu (W-42): the name with "Sign out", or "Sign in again" once the sign-in
  has run out. In the menu closed to its icons only the button's icon shows, named by its label and tooltip. It is in the menu
  because the header is hidden beside the page (app.css).
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import NavIcon from './NavIcon.svelte';

    const {
        user,
        expired,
        closed,
        onsignin,
        onsignout,
    }: {
        user: string;
        expired: boolean;
        closed: boolean;
        onsignin: () => void;
        onsignout: () => void;
    } = $props();
    const t = getMessages();
    const label = $derived(expired ? t('signin.again') : t('signin.out'));
</script>

<div class="account" class:closed>
    {#if !closed}
        <p class="user" title={user}>{user}</p>
        {#if expired}<p class="expired" role="status">{t('signin.ended')}</p>{/if}
    {/if}
    <button
        type="button"
        class:expired
        aria-label={closed ? label : undefined}
        title={closed ? `${label} (${user})` : undefined}
        onclick={() => {
            if (expired) onsignin();
            else onsignout();
        }}
    >
        <span class="icon" aria-hidden="true"><NavIcon name={expired ? 'signin' : 'signout'} /></span>
        {#if !closed}{label}{/if}
    </button>
</div>

<style>
    .account {
        padding: var(--t-space-3) 0 var(--t-space-2);
        border-top: 1px solid var(--t-color-border);
    }
    p {
        margin: 0;
        padding: 0 0.75rem;
        overflow-wrap: anywhere;
    }
    .user {
        font-weight: 600;
    }
    p.expired {
        color: var(--t-color-danger);
    }
    button {
        display: flex;
        align-items: center;
        gap: 0.75rem;
        width: 100%;
        min-height: 44px;
        padding: 0 0.75rem;
        border: 0;
        border-radius: 8px;
        background: none;
        color: var(--t-color-accent);
        font: inherit;
        cursor: pointer;
    }
    button:hover {
        background: var(--t-color-bg-subtle);
    }
    button.expired {
        margin-top: var(--t-space-2);
        background: var(--t-color-accent);
        color: var(--t-color-accent-fg);
    }
    .closed button {
        justify-content: center;
        padding: 0;
    }
    .icon {
        display: inline-flex;
        width: 1.25rem;
        height: 1.25rem;
    }
</style>
