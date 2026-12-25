<script lang="ts">
    // The design system's root with the catalogues (the app's, the model's, then the
    // components'), then the app; with Entra ID (W-42) the app only once signed in, else the sign-in page.
    import { en as designEn, getMessages, ThemeRoot } from '@clorat/tarol-design';
    import App from './App.svelte';
    import SignInPage from './lib/SignInPage.svelte';
    import { appEn } from './lib/messages';
    import { signInMessage, type SignInState } from './lib/signin';
    import { en as modelEn } from './lib/tarol/messages';

    const { signIn = { kind: 'off' } }: { signIn?: SignInState } = $props();
</script>

{#snippet signedOut(state: Extract<SignInState, { kind: 'signed-out' }>)}
    {@const t = getMessages()}
    <SignInPage
        message={state.error === null ? undefined : t(signInMessage(state.error), { error: state.error })}
        onsignin={() => void state.signIn()}
    />
{/snippet}

<ThemeRoot theme="light" locale="en" messages={[appEn, modelEn, designEn]}>
    {#if signIn.kind === 'off'}
        <App />
    {:else if signIn.kind === 'signed-in'}
        <App tokens={signIn.tokens} account={signIn.account} />
    {:else if signIn.kind === 'redirecting'}
        <SignInPage redirecting />
    {:else}
        {@render signedOut(signIn)}
    {/if}
</ThemeRoot>
