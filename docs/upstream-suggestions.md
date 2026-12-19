# Upstream suggestions

What the Tarol frameworks lacked while building Workbook. Each goes to the framework's own repository, following its rules;
Workbook works around none of them silently.

| # | Framework | Suggestion | Seen |
|---|---|---|---|
| WS-1 | Tarol-Language | A self-loop in `transitions` (`Published -> Published`, publishing a new version) passes `tarol check` but the generated C# fails with TPRM018. Either `check` refuses it, or the generator supports a step that stays in its state. Workbook publishes with `transitions Draft -> Published` only; a republish works because the command is implemented in code. | model/checklist.tarol, PublishChecklist |
| WS-2 | Tarol-Language | A `route` override does not get the context's `routePrefix` (`route POST "/checklists/copy"` became `/checklists/copy`, not `/api/checklists/copy`). Apply the prefix, or say in the skill that a route is absolute. | CopyChecklist |
| WS-3 | Tarol-Svelte (codegen) | `tarol-codegen --strict` refuses every OpenAPI entry without `x-tarol-kind`, so a hand-written endpoint (the preview, the PDF) has to be excluded from the document and called untyped. A kind for plain endpoints (e.g. `x-tarol-kind: custom`) would keep them typed. | ChecklistPreview.cs, RunPdf.cs |
| WS-4 | Tarol-Language | `Photo` and `scan` (pictures and barcodes on a phone) are needed for receiving goods; they are in the next release, not in 0.1.0-preview.34. | decisions W-10 |
| WS-5 | Tarol-Net | The OpenAPI document answered 500 until `ProblemDetails` was in the host's own JSON source-generation context (reflection JSON is off). `AddTarol` could register it, since every host with hand-written endpoints meets it. | ChecklistPreview.cs, HostJson |
| WS-6 | Tarol-Svelte (components) | `ScreenApp`'s menu stacks above the page on a phone; Workbook starts it closed (`navClosed`) and closes it after a choice. A default for small screens (closed, or the bottom bar) would suit phone-first apps. | App.svelte |
