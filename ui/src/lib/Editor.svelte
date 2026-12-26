<!--
  @component
  The admin's editor for a checklist's text (a laptop page): the text on the left with line numbers, on the right what a
  worker will see and the mistakes by line, both from the server's parser as the admin types (the operation
  PreviewChecklist, the same parser a release uses). Save draft keeps the text; Release for testing makes it the version in test, which
  somebody releases for work after its test runs (Release.svelte, W-45). Below the text:
  a cheat sheet, the language's full description with Copy for a chat AI, and, when the server has an AI configured,
  Write with AI (the operation DraftChecklist), whose text lands in the editor unsaved.
-->
<script lang="ts">
    import { Button, getMessages, getToasts, Spinner } from '@clorat/tarol-design';
    import { action, getTarol, query } from '@clorat/tarol-svelte';
    import { requests, tarol, type ChecklistDetails, type ChecklistId, type LanguageInfo } from './api';
    import ChecklistView from './ChecklistView.svelte';
    import { toDefinition, type ParseResult } from './checklist';

    const { id }: { id: string } = $props();
    const t = getMessages();
    const toasts = getToasts();
    const checklist = $derived(id as ChecklistId);
    const api = tarol(getTarol().client);

    const details = query<ChecklistDetails>(() => requests.checklistDetails({ checklist }));
    const save = action(requests.saveDraft);
    const publish = action(requests.releaseForTesting);

    let source = $state<string | null>(null);
    let preview = $state<ParseResult | null>(null);
    let previewFailed = $state(false);
    let area = $state<HTMLTextAreaElement | undefined>();
    let language = $state<LanguageInfo | null>(null);
    let wish = $state('');
    let writing = $state(false);
    let aiError = $state<string | null>(null);

    // the language's description, the chat prompt and whether Write with AI is there
    $effect(() => {
        void api.queries.describeChecklistLanguage().then((r) => {
            if (r.ok) language = r.value;
        });
    });

    async function copyPrompt(): Promise<void> {
        if (!language) return;
        try {
            await navigator.clipboard.writeText(language.prompt);
            toasts.show(t('editor.copied'), { kind: 'success' });
        } catch {
            toasts.show(t('editor.copyFailed'), { kind: 'error' });
        }
    }

    async function writeWithAi(): Promise<void> {
        writing = true;
        aiError = null;
        try {
            const r = await api.operations.draftChecklist({ request: wish, source: text === '' ? null : text });
            if (!r.ok) {
                // the code's message: an empty or too long request, or the AI not answering (its reason is in the server's log)
                const { violation } = r;
                const code = violation.kind === 'error' ? violation.code : Object.values(violation.errors)[0]?.[0];
                aiError =
                    code === undefined || code === 'Length' || code === 'Required'
                        ? t('Workbook.RequestEmpty')
                        : t(code);
                return;
            }
            source = r.value.source;
            toasts.show(t(r.value.diagnostics.length === 0 ? 'editor.aiWrote' : 'editor.aiWroteMistakes'), {
                kind: 'success',
            });
        } finally {
            writing = false;
        }
    }
    let gutter = $state<HTMLDivElement | undefined>();

    // the text starts as the saved draft, once it is read
    $effect(() => {
        if (source === null && details.value) source = details.value.draft;
    });

    const text = $derived(source ?? '');
    const dirty = $derived(details.value !== undefined && source !== null && source !== details.value.draft);
    const lines = $derived(text.split('\n').length);
    const errors = $derived(new Set((preview?.diagnostics ?? []).map((d) => d.line)));
    const retired = $derived(details.value?.state === 'Retired');

    // the preview, a moment after the admin stops typing
    $effect(() => {
        const current = text;
        if (source === null) return;
        const controller = new AbortController();
        const timer = setTimeout(() => {
            void api.operations.previewChecklist({ source: current }, { signal: controller.signal }).then((r) => {
                // an answer to an older text is dropped: the text changed and its own request is on the way
                if (controller.signal.aborted) return;
                if (r.ok) preview = { ...r.value, definition: r.value.definition && toDefinition(r.value.definition) };
                previewFailed = !r.ok;
            });
        }, 300);
        return () => {
            clearTimeout(timer);
            controller.abort();
        };
    });

    // a closed tab with unsaved text asks first
    $effect(() => {
        if (!dirty) return;
        const warn = (event: BeforeUnloadEvent): void => {
            event.preventDefault();
        };
        addEventListener('beforeunload', warn);
        return () => {
            removeEventListener('beforeunload', warn);
        };
    });

    async function saveDraft(): Promise<boolean> {
        if (!dirty) return true;
        const result = await save.run({ checklist, draft: text });
        if (result?.ok) {
            await details.refresh();
            toasts.show(t('editor.saved'), { kind: 'success' });
            return true;
        }
        return false;
    }

    async function testDraft(): Promise<void> {
        if (!(await saveDraft())) return;
        const version = (details.value?.lastVersion ?? 0) + 1;
        const result = await publish.run({ checklist });
        if (result?.ok) {
            await details.refresh();
            toasts.show(t('editor.inTestNow', { version }), { kind: 'success' });
        }
    }

    function goTo(line: number): void {
        if (!area) return;
        const starts = text.split('\n').slice(0, line - 1);
        const at = starts.reduce((n, l) => n + l.length + 1, 0);
        area.focus();
        area.setSelectionRange(at, at + (text.split('\n')[line - 1]?.length ?? 0));
        area.scrollTop = Math.max(0, (line - 4) * 21);
    }

    function keys(event: KeyboardEvent): void {
        // a tab is a mistake in the language: the Tab key writes two spaces
        if (event.key === 'Tab' && !event.shiftKey && area) {
            event.preventDefault();
            area.setRangeText('  ', area.selectionStart, area.selectionEnd, 'end');
            source = area.value;
        }
        if ((event.ctrlKey || event.metaKey) && event.key === 's') {
            event.preventDefault();
            void saveDraft();
        }
    }
</script>

{#if details.value}
    {@const d = details.value}
    <section class="editor">
        <header class="head">
            <div>
                <h1>{t('editor.title')}: {d.title}</h1>
                <p class="meta">
                    {#if retired}{t('editor.retired')}
                    {:else if d.currentVersion === 0}{t('editor.neverPublished')}
                    {:else}{t('editor.publishedVersion', { version: d.currentVersion })}{/if}
                    {#if d.inTest}
                        · <a href={`#/checklists/${d.id}/release`}>
                            {t('editor.testVersion', { version: d.lastVersion })}
                        </a>
                    {/if}
                    · <span class:dirty>{dirty ? t('editor.unsaved') : t('editor.upToDate')}</span>
                </p>
            </div>
            <div class="buttons">
                <a class="back" href={`#/checklists/${d.id}`}>{t('editor.back')}</a>
                <Button
                    variant="secondary"
                    disabled={!dirty || retired}
                    loading={save.pending}
                    onclick={() => void saveDraft()}
                >
                    {t('editor.save')}
                </Button>
                <Button
                    disabled={retired || (preview?.diagnostics.length ?? 1) > 0}
                    loading={publish.pending}
                    onclick={() => void testDraft()}
                >
                    {t('editor.test', { version: d.lastVersion + 1 })}
                </Button>
            </div>
        </header>
        {#if save.code}<p class="error" role="alert">{t(save.code)}</p>{/if}
        {#if publish.code}<p class="error" role="alert">{t(publish.code)}</p>{/if}

        <div class="panes">
            <div class="pane source">
                <label for="checklist-source">{t('editor.source')}</label>
                <div class="code">
                    <div class="gutter" bind:this={gutter} aria-hidden="true">
                        {#each { length: lines }, index (index)}
                            <span class:bad={errors.has(index + 1)}>{index + 1}</span>
                        {/each}
                    </div>
                    <textarea
                        id="checklist-source"
                        bind:this={area}
                        value={text}
                        oninput={(e) => (source = e.currentTarget.value)}
                        onscroll={(e) => {
                            if (gutter) gutter.scrollTop = e.currentTarget.scrollTop;
                        }}
                        onkeydown={keys}
                        spellcheck="false"
                        readonly={retired}
                        wrap="off"></textarea>
                </div>
                {#if language?.ai && !retired}
                    <form
                        class="ai"
                        onsubmit={(e) => {
                            e.preventDefault();
                            void writeWithAi();
                        }}
                    >
                        <label for="ai-wish">{t(text.trim() === '' ? 'editor.aiNew' : 'editor.aiChange')}</label>
                        <textarea
                            id="ai-wish"
                            bind:value={wish}
                            rows="3"
                            maxlength="4000"
                            placeholder={t('editor.aiHint')}></textarea>
                        <div class="row">
                            <Button type="submit" disabled={wish.trim() === ''} loading={writing}>
                                {t('editor.aiWrite')}
                            </Button>
                            <span class="meta">{t('editor.aiNote')}</span>
                        </div>
                        {#if aiError}<p class="error" role="alert">{aiError}</p>{/if}
                    </form>
                {/if}
                <details class="help">
                    <summary>{t('editor.help')}</summary>
                    <pre>{t('editor.cheatSheet')}</pre>
                    <p>{t('editor.helpMore')}</p>
                </details>
                <details class="help">
                    <summary>{t('editor.language')}</summary>
                    <div class="row">
                        <Button disabled={!language} onclick={() => void copyPrompt()}>{t('editor.copyPrompt')}</Button>
                        <span class="meta">{t('editor.copyPromptHint')}</span>
                    </div>
                    {#if language}<pre class="description">{language.description}</pre>{/if}
                </details>
            </div>
            <div class="pane">
                <h2>{t('editor.problems')}</h2>
                {#if previewFailed}
                    <p class="error">{t('editor.previewFailed')}</p>
                {:else if !preview}
                    <p><Spinner /></p>
                {:else if preview.diagnostics.length === 0}
                    <p class="ok">{t('editor.noProblems')} {t('editor.items', { count: preview.itemCount })}</p>
                {:else}
                    <ul class="problems">
                        {#each preview.diagnostics as problem, index (index)}
                            <li>
                                <button
                                    type="button"
                                    onclick={() => {
                                        goTo(problem.line);
                                    }}
                                >
                                    {t('editor.line', { line: problem.line })}
                                </button>
                                {problem.message}
                            </li>
                        {/each}
                    </ul>
                {/if}
                <h2>{t('editor.preview')}</h2>
                <div class="preview">
                    {#if preview?.definition}<ChecklistView definition={preview.definition} />{/if}
                </div>
            </div>
        </div>
    </section>
{:else if details.violation}
    <p role="alert">{t(details.violation.kind === 'error' ? details.violation.code : 'Unexpected')}</p>
{:else}
    <p><Spinner /> {t('app.loading')}</p>
{/if}

<style>
    .editor {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
    }
    .head {
        display: flex;
        justify-content: space-between;
        align-items: flex-start;
        gap: 1rem;
        flex-wrap: wrap;
    }
    h1 {
        font-size: 1.3rem;
        margin: 0;
    }
    h2 {
        font-size: 1rem;
        margin: 0 0 0.5rem;
    }
    .meta {
        margin: 0.25rem 0 0;
        color: var(--t-color-fg-muted);
    }
    .dirty {
        color: var(--t-color-warning);
        font-weight: 600;
    }
    .buttons {
        display: flex;
        gap: 0.5rem;
        align-items: center;
    }
    .back {
        margin-right: 0.5rem;
    }
    .panes {
        display: grid;
        grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr);
        gap: 1rem;
    }
    .pane {
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
        min-width: 0;
    }
    .code {
        display: flex;
        border: 1px solid var(--t-color-border);
        border-radius: 6px;
        height: 70vh;
        overflow: hidden;
        font:
            14px/21px ui-monospace,
            SFMono-Regular,
            Menlo,
            Consolas,
            monospace;
    }
    .gutter {
        overflow: hidden;
        padding: 0.5rem 0;
        background: var(--t-color-bg-subtle);
        color: var(--t-color-fg-muted);
        text-align: right;
        user-select: none;
        min-width: 3rem;
    }
    .gutter span {
        display: block;
        padding: 0 0.5rem;
    }
    .gutter span.bad {
        background: var(--wb-danger-tint);
        color: var(--t-color-danger);
        font-weight: 700;
    }
    textarea {
        flex: 1;
        border: 0;
        resize: none;
        padding: 0.5rem;
        font: inherit;
        outline: none;
        white-space: pre;
        overflow: auto;
        tab-size: 2;
    }
    .preview {
        background: var(--t-color-bg);
        border: 1px solid var(--t-color-border);
        border-radius: 6px;
        padding: 0.75rem;
        max-height: 55vh;
        overflow: auto;
    }
    .problems {
        margin: 0;
        padding: 0;
        list-style: none;
        display: flex;
        flex-direction: column;
        gap: 0.25rem;
        max-height: 12rem;
        overflow: auto;
    }
    .problems button {
        background: none;
        border: 0;
        padding: 0;
        margin-right: 0.4rem;
        color: var(--t-color-danger);
        font: inherit;
        font-weight: 600;
        text-decoration: underline;
        cursor: pointer;
    }
    .ok {
        color: var(--t-color-success);
        margin: 0;
    }
    .error {
        color: var(--t-color-danger);
        margin: 0;
    }
    .ai {
        background: var(--t-color-bg);
        display: flex;
        flex-direction: column;
        gap: 0.35rem;
        padding: 0.6rem;
        border: 1px solid var(--t-color-border);
        border-radius: 6px;
    }
    .ai textarea {
        font: inherit;
        padding: 0.4rem;
        white-space: pre-wrap;
        border: 1px solid var(--t-color-border);
        border-radius: 4px;
        resize: vertical;
    }
    .row {
        display: flex;
        align-items: center;
        gap: 0.75rem;
        flex-wrap: wrap;
        margin: 0.5rem 0;
    }
    .description {
        white-space: pre-wrap;
        max-height: 60vh;
    }
    .help pre {
        background: var(--t-color-bg-subtle);
        padding: 0.75rem;
        border-radius: 6px;
        overflow: auto;
        font-size: 13px;
    }
</style>
