<script lang="ts">
    // The design system's root with the catalogues (the app's, the model's, then the components'), then the app.
    import { en as designEn, ThemeRoot } from '@clorat/tarol-design';
    import App from './App.svelte';
    import { appEn } from './lib/messages';
    import { en as modelEn } from './lib/tarol/messages';
</script>

<ThemeRoot theme="light" locale="en" messages={[appEn, modelEn, designEn]}>
    <App />
</ThemeRoot>
