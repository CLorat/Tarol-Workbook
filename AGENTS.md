# AGENTS.md

Instructions for coding agents working in **Tarol-Workbook**. `CLAUDE.md` points here.

## What this repository is

Tarol Workbook is the warehouse's checklist tool. Admins write checklists (mostly for receiving goods, often one per
customer) in a small Markdown-like language. Workers pick one on a phone, work through it item by item, and complete it.
A completed checklist is kept and can be downloaded as a PDF. It is built on Tarol: the model in `model/*.tarol`
generates the .NET backend's plumbing and the UI's manifest; the checklist language, the rules and the PDF are written
by hand.

Read `PROGRESS.md` (where the work stands), `docs/decisions.md` and `docs/checklist-language.md` first.

## Build, test, check

```bash
npm ci && npm run model:check                     # the model (tarol check); model:generate writes the generated files
dotnet build net/Workbook.slnx                    # warnings are errors
dotnet test --solution net/Workbook.slnx          # parser, answers, PDF, the host over HTTP, the model's generated tests; PostgreSQL in a container (needs Docker)
cd ui && pnpm install --frozen-lockfile
pnpm api:generate                                 # after a backend change: openapi.json → src/lib/api.ts
pnpm verify                                       # format, lint, typecheck, unit tests, build (500 kB chunk budget)
pnpm e2e                                          # Playwright on the seeded host: a phone for the worker, a laptop for the admin
cd .. && npm run lens -- test .                   # the model's tests again, on the running host: sign-in, access, store, reactions, lists (3 s)
npm run lens -- live .                            # the app beside its model: http://lens.localhost:4800
```

GitHub Packages needs a token with `read:packages` in `NODE_AUTH_TOKEN` (npm) and for NuGet (`nuget.config`).

## Where things are

| Path | Content |
|---|---|
| `model/` | the Tarol model: checklists, runs, access, screens, tests |
| `net/Workbook/` | generated code (never edit), plus by hand `Workbook.Code.cs`, `Workbook.Operations.cs` (the operations' code: preview, language, AI draft, PDF) and `Language/` (parser, definition, answer rules, the AI client) |
| `net/Workbook.Host/` | the host: sign-in, people's names, the codes for a release and IT's settings (`WorkbookPeople`, W-47), storage, the AI's settings, the other runs' answers endpoint, the PDF's layout (`Pdf/`: `RunPdf` is the `IRunReport`, `RunReportContent` says what, `RunReport` lays it out with QuestPDF) |
| `net/Workbook.Tests/` | xUnit tests; `Workbook.Model.Tests.cs` is generated |
| `ui/src/lib/` | `Start`, `Runner`, `ItemCard`/`ItemTree` (the phone), `Editor`, `ChecklistView`, `checklist.ts` (the rules' mirror), `offline.ts`/`offline.svelte.ts` (the answers that wait in tarol-client's outbox, W-35); `tarol/` and `api.ts` are generated |
| `tarol-lens.json` | how Tarol Lens starts Workbook (W-43): the seeded host, the app, ada (admin), kim and lee (workers), and the AI service it plays; no secrets |
| `model/scenarios/` | tests recorded in the lens, one file each; part of the model like `model/tests.tarol` |
| `seed/checklists.json` | the example checklists and runs, loaded into an empty store |
| `deploy/` | the image with PostgreSQL on your own machine; the test site is deployed by CLorat/tarol-deploy |

## Rules

* `.tarol` files: use the `tarol-model` skill (`.claude/skills/tarol-model`). Generated files are never edited; regenerate
  with `npm run model:generate` and commit the model and the generated files together.
* The server decides. `ui/src/lib/checklist.ts` mirrors `net/Workbook/Language/ChecklistAnswers.cs` so the phone shows what
  the server will decide; change both together, with tests on both sides.
* A mistake somebody saw in the app becomes a test of the model first: do it again in `npm run lens -- live .`, correct the recorded test to what
  should have happened, save it (`model/scenarios/`), and run `npm run model:generate`. The skill comes with the package:
  `node_modules/@clorat/tarol-lens/skills/tarol-lens/SKILL.md`.
* A change to the checklist language updates `docs/checklist-language.md`, the parser's tests and the editor's cheat sheet
  (`editor.cheatSheet` in `ui/src/lib/messages.ts`).
* Follow Tarol-Net's conventions for .NET and Tarol-Svelte's for the UI. What they lack goes into
  `docs/upstream-suggestions.md`; never work around a framework gap silently.
* Warnings are errors. Never `NoWarn`; configure a rule in `.editorconfig` with a reason, or suppress at the narrowest
  scope with a `Justification`.
* Every check (a parser rule, a guard, a deploy safeguard) has a test that fails once on purpose.
* Verify, don't assume: run the tests, run the app, look at screenshots (`ui/test-results/*.png` after `pnpm e2e`). Label
  claims **[verified]** / **[verified by reading]** / **[unverified]**.
* No secrets in git. Do not add licence headers or change licensing (open decision). Never publish packages publicly.
* Commits are small, with an imperative subject; the body explains why.
