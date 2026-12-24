<!--
  @component
  A link to a run's PDF: a click asks the operation PrintRun with the typed client and saves the file it answers (saveFile), so a
  refusal shows its message instead of downloading the error as a file. The href stays the operation's route, for a new tab.
-->
<script lang="ts">
    import { saveFile } from '@clorat/tarol-client';
    import { getMessages, getToasts } from '@clorat/tarol-design';
    import { getTarol } from '@clorat/tarol-svelte';
    import { requests, tarol, type RunId } from './api';

    const {
        run,
        trail = false,
        label,
        class: className,
    }: { run: RunId; trail?: boolean; label: string; class: string } = $props();
    const t = getMessages();
    const toasts = getToasts();
    const api = tarol(getTarol().client);
    const href = $derived(requests.printRun({ run }).path + (trail ? '?trail=true' : ''));
    let busy = $state(false);

    async function download(event: MouseEvent): Promise<void> {
        event.preventDefault();
        if (busy) return;
        busy = true;
        try {
            const r = await api.operations.printRun({ run, trail });
            if (r.ok) saveFile(r.value);
            else toasts.show(t(r.violation.kind === 'error' ? r.violation.code : 'Unexpected'), { kind: 'error' });
        } finally {
            busy = false;
        }
    }
</script>

<a class={className} {href} download aria-busy={busy} onclick={download}>{label}</a>
