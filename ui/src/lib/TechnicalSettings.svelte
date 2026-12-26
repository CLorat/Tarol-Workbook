<!--
  @component
  IT's page (W-47): Tarol's admin pages over the host's admin entry, open at the settings (the mail server, how long people are
  remembered). Loaded when it is opened, as only IT needs it. The server decides who may: the role it.
-->
<script lang="ts">
    import { getMessages, Spinner } from '@clorat/tarol-design';

    const t = getMessages();
    const admin = import('@clorat/tarol-admin');
</script>

<section>
    <h1>{t('settings.title')}</h1>
    <p>{t('settings.intro')}</p>
    {#await admin}
        <p><Spinner /> {t('app.loading')}</p>
    {:then { AdminApp }}
        <AdminApp prefix="/api/admin" section="settings" />
    {:catch}
        <p role="alert">{t('error.generic')}</p>
    {/await}
</section>

<style>
    section {
        max-width: 60rem;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0 0 0.5rem;
    }
    p {
        margin: 0 0 1rem;
    }
</style>
