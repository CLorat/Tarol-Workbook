<!--
  @component
  The page a person sees with Entra ID on (W-42) whenever they are not signed in with a Workbook role: on the way to Microsoft,
  after Microsoft refused (its error in plain words), when the sign-in expired or the account has no role. Always with a way
  on: "Sign in with Microsoft", and once signed in the name and "Sign out". The app's pages are not shown.
-->
<script lang="ts">
    import { Button, getMessages, Spinner } from '@clorat/tarol-design';

    const {
        message,
        redirecting = false,
        user,
        signInLabel,
        onsignin,
        onsignout,
    }: {
        /** The explanation, already translated; shown as an alert unless it is the plain introduction. */
        message?: string | undefined;
        /** Whether the browser is on its way to Microsoft (no buttons then). */
        redirecting?: boolean;
        /** The signed-in person's name, when they are signed in but may not see the pages. */
        user?: string | undefined;
        signInLabel?: string | undefined;
        onsignin?: (() => void) | undefined;
        onsignout?: (() => void) | undefined;
    } = $props();
    const t = getMessages();
    let busy = $state(false);

    function signIn(): void {
        busy = true;
        onsignin?.();
    }
</script>

<main class="signin">
    <section class="card" aria-labelledby="signin-title">
        <h1 id="signin-title">{t('signin.title')}</h1>
        {#if redirecting}
            <p class="status" role="status"><Spinner />{t('signin.redirecting')}</p>
        {:else}
            {#if user}<p class="user">{t('signin.as', { user })}</p>{/if}
            {#if message}<p class="message" role="alert">{message}</p>{:else}<p>{t('signin.intro')}</p>{/if}
            <div class="buttons">
                {#if onsignin}
                    <Button variant="primary" loading={busy} onclick={signIn}>
                        {signInLabel ?? t('signin.button')}
                    </Button>
                {/if}
                {#if onsignout}<Button variant="ghost" onclick={onsignout}>{t('signin.out')}</Button>{/if}
            </div>
        {/if}
    </section>
</main>

<style>
    .signin {
        min-height: 100vh;
        display: grid;
        place-items: center;
        padding: var(--t-space-4);
        box-sizing: border-box;
        background: var(--t-color-bg-subtle);
    }
    .card {
        max-width: 32rem;
        width: 100%;
        padding: var(--t-space-6);
        border: 1px solid var(--t-color-border);
        border-radius: var(--t-radius-2);
        background: var(--t-color-bg);
    }
    h1 {
        margin: 0 0 var(--t-space-4);
        font-size: 1.5rem;
    }
    .message {
        padding: var(--t-space-3);
        margin: 0;
        border-left: 3px solid var(--t-color-danger);
        background: var(--t-color-bg-muted);
    }
    .status {
        display: flex;
        align-items: center;
        gap: var(--t-space-2);
    }
    .buttons {
        display: flex;
        gap: var(--t-space-3);
        margin-top: var(--t-space-4);
    }
</style>
