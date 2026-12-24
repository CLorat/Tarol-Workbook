# Upstream suggestions

What the Tarol frameworks lacked while building Workbook (Tarol-Net and @clorat/tarol 0.1.0-preview.34, Tarol-Svelte
0.1.0-preview.31; updated for Tarol 0.8.0-beta.1, all three parts in lockstep, on 2026-12-24). Each goes to the framework's own repository, following its rules; Workbook works around none of them
silently. Every entry was met while building (an error, a refused check or a failing build), not read in the docs.

## Bugs: `tarol check` passes, something later fails

| # | Framework | What happens | Suggestion | Where |
|---|---|---|---|---|
| WS-1 | Tarol-Language | A self-loop in `transitions` (`Published -> Published`, publishing a new version) passes `tarol check`, but the generated C# fails to build (TPRM018). | `check` refuses it with the reason, or the generator supports a step that stays in its state. | model/checklist.tarol, PublishChecklist |
| WS-7 | Tarol-Language | A command implemented in code that raises an event outside its declared `transitions` passes `check` and the build, and is refused only at run time (`Lifecycle.ForbiddenStep`). | Say in the skill that a code command's events need a transition, or check it in the generated tests. | PublishChecklist |
| WS-2 | Tarol-Language | A `route` override does not get the context's `routePrefix`: `route POST "/checklists/copy"` became `/checklists/copy`, not `/api/checklists/copy`. | Apply the prefix, or say in the skill that a route is absolute. | CopyChecklist |

## Limits of the language

| # | What can't be said | Workaround in Workbook | Suggestion |
|---|---|---|---|
| WS-8 | Replacing an entry of a list (a changed answer). A list column takes one statement per event, so remove and add can't happen in one event. | `AnswerItem` emits `Cleared when any(...)`, then `Answered`: two events per changed answer. | An upsert statement for lists (`replace answers where item = …`). |
| WS-9 | Only an `emits … when` together with an unconditional `emits`. | The unconditional `Answered` above. | Allow a command whose every emit is conditional, if one always holds. |
| WS-10 | One `frozen` declaration per aggregate, so one error for every frozen state. | `RunClosed` for both completed and cancelled runs, where `RunCompleted` and `RunCancelled` would tell the worker more. | One `frozen in X raises E` per state. |
| WS-11 | Sorting a list by an optional column (e.g. *completed at*). | Runs sort by started at, reference, name or title only. | Sort optional columns with nulls last. |
| WS-12 | A `loads` loader can't read the command's input. | none needed yet | Pass the input to loaders, e.g. to load the checklist a run is started on. |
| WS-13 | `published` is a keyword and `version` a reserved field name, both natural names for a versioned document. | `publishedSource`, `currentVersion`, `checklistVersion`. | Allow keywords as field names where the grammar can tell them apart, or list the reserved words in the skill. |
| WS-19 | A model with `reactsTo` generates `[OnEvent]` reactions, but nothing tells the host to run them: without `WithReactions(GeneratedReactions.Set)` and `AddReactionWorker()` they never run, silently (Tarol-Language's rentals host doesn't register them either). | Program.cs registers both; the e2e test fails without them. | `tarol generate` lists the host registration a model with reactions needs (as it lists holes), or the skill says it. |
| WS-4 | (Done with 0.1.0-preview.35: W-17, W-18.) Photos and barcodes (`Photo`, `scan`): pictures of a broken seal or damaged pallet are what receiving goods needs most. | — | — |

## Gaps in the client and components (Tarol-Svelte)

| # | What happens | Workaround | Suggestion |
|---|---|---|---|
| WS-3 | `tarol-codegen --strict` refuses every OpenAPI entry without `x-tarol-kind`, so a hand-written endpoint (the preview, the PDF) must be left out of the document and called untyped. | `.ExcludeFromDescription()`, plain `fetch` and links. | A kind for plain endpoints (e.g. `x-tarol-kind: custom`) that stays typed. |
| WS-14 | A POST that changes nothing (the editor's live preview) can only go through `client.change`, which revalidates every open query after each call. | Plain `fetch` with a 300 ms debounce. | A request kind for side-effect-free POSTs, or `change(…, { revalidate: false })`. |
| WS-16 | `ScanInput` always shows its label, so in a card whose question is the heading it repeats the question. | A short label, "Code". | A `labelHidden` option (visually hidden label, still the input's name and the camera dialog's title). |
| WS-17 | `ScanInput` turns a scanner's closing Enter into "focus the next field", and its own `onkeydown` replaces one passed in; `onscan` fires for the camera only. A form with one field has no way to act on a typed scan but to listen to the form. | The card's form saves on an Enter from its input. | Call `onscan` for a scanner's Enter too (or add `onenter`), so every way of scanning ends in one callback. |
| WS-18 | (Done with 0.8.0-beta.1: a file view's shape has `fields: {}`; App.svelte passes the generated `shapes`.) tarol-codegen writes a file view's shape (`kind: "file"`) without `fields`, but `tarol-components`' `Shapes` requires `fields` on every read, so `ScreenApp` doesn't take the generated `shapes` once the model has a photo. | `App.svelte` passes the reads that have fields (a type guard, no cast). | Make `fields` optional for a file read, or write `fields: {}`. |
| WS-20 | `PhotoInput` always shows its large preview box ("No photo yet.") before a photo is chosen; for a list of photos sent one by one it takes a phone's whole screen per question. | none (it shows) | A compact mode without the empty preview. |
| WS-21 | Tarol.Audit diffs each event member against the last value of the same name on the same object. For records in a list (a run's answers: `Answered { item, value }`), item B's value reads as a change from item A's, and an equal value writes no row, so the change log misses answers. | `Run.trail`, built in the model from the run's events (W-19). | A per-event mode ("each event is a fact"), or a key member that makes `(object, key, field)` the diff's identity. |
| WS-23 | The model generator (`@clorat/tarol` 0.1.0-preview.35, and `packages/generator-net/src/tests.ts` on Tarol-Language's main) crashes on a model test of a command with `reads X` without `at` (a per-tenant aggregate): `changeArgs` looks up an input named `undefined`. An optional read (`reads X optional`) gives no fields, and a `loads` value can't be used in a creating command's expressions. Also, a field of a value type with a default (`source: ValueListsSource = ""`) generates C# that doesn't compile (a string assigned to the value object). | The value lists are an ordinary aggregate created by the seed; `StartRun` takes its id (`reads ValueLists at input.lists`), the start form finds it in `ValueListsIndex` (W-27). No default on the field. | Skip reads without `at` in `changeArgs` (they have no input) and arrange the per-tenant aggregate from the test's `given`; emit `Value.Create(…)` for a value-typed default, or refuse it in `tarol check`. |
| WS-24 | `ScreenApp`'s `nav` slot renders above the generated groups, so a hand-written admin page (Value lists) can't sit in the "Admin" group beside the model's screens. | The link is at the top of the menu, shown to admins only. | A way to put a custom route into a navigation group (a `group` on the route, or a slot per group). |
| WS-25 | Tarol-Net's default body limit (64 KiB, `ChangeEndpointOptions.MaxBody`) is far below what a model's own values allow: `value ChecklistSource: Text (length 0..100000)` passes `tarol check` and the build, and a valid input answers 413 only at run time. | The host sets `MaxBody` to 1 MiB (W-29), proven by an e2e test. | The generator derives the limit from the longest input (6 bytes per character), or `tarol check` warns when a value's length can't fit the default. |
| WS-6 | `ScreenApp`'s menu stacks above the page on a phone, pushing the checklist below the fold. | Start it closed (`navClosed`) on narrow screens and close it after a choice. | A default for small screens (closed, or the bottom bar) for phone-first apps. |

## Gaps in the backend (Tarol-Net)

| # | What happens | Workaround | Suggestion |
|---|---|---|---|
| WS-22 | A change can't decide on what other aggregates hold beyond one field's `unique` claim: "this SSCC was received by another run of the checklist" lives in other runs' answer lists, and a change never reads a projection (it lags the commit). | `RunsElsewhere`: a host endpoint searches the `runs` read model; the phone warns and asks for a note, the PDF names the other run (W-26). The server doesn't refuse a missing note for it, and the stored answer is no deviation. | A claim on a list element (`unique item.value per checklist across runs`, released when a run is cancelled), or a documented "check against a read model before the change" pattern, so such an answer can be a deviation the server enforces. |
| WS-5 | The OpenAPI document answered 500 until `ProblemDetails` was in the host's own JSON source-generation context (reflection JSON is off). | `HostJson` registers it. | `AddTarol` registers it, since every host with hand-written endpoints meets it. |
| WS-15 | No binary or file answer for a view (a PDF, later a photo). | A hand-written endpoint that loads with `ChangeEndpoints.Load` (tenant, `Read<Run>`, ETag) and writes the bytes. | A documented pattern or helper for a download of an aggregate's view, so it stays in the role map and the OpenAPI document. |
