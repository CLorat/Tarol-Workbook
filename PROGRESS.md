# Progress

## First release (2026-12-19)

| Part | State |
|---|---|
| Model: checklists (draft, published versions, retired), runs (answers, deviations, complete, cancel), roles admin and worker, screens | done; `tarol check` clean, 14 model tests |
| Checklist language: parser with mistakes by line, keys, conditions, ranges, expected answers | done; `docs/checklist-language.md`, parser tests |
| Admin editor: text with line numbers, the server parser's live preview and mistakes, save, publish | done; e2e on a laptop |
| Phone runner: start with reference and name, items by kind, conditions, deviation notes, progress, complete | done; e2e on a Pixel 7 viewport with axe |
| Completed runs: list, read-only answers, PDF (A4, deviations highlighted, page numbers, Europe/Berlin times) | done |
| Image with PostgreSQL, CI, the test site | CI publishes the image from `main` [verified]; CLorat/tarol-deploy deploys it to https://check.dev.lorat.eu, which answers with the app [verified] (W-13) |

## Language v2 and AI drafting (2026-12-22)

| Part | State |
|---|---|
| Plain-lines format; If on its own or another question's answer, conditional sections; For each after a count, a choice, or rows the worker adds | done; parser, printer and answer-rule tests on both sides (a shared fixture keeps the phone's mirror equal to the server) [verified] |
| First-format texts read and converted in one click; the seed in the new format | done; round-trip tests, e2e [verified] |
| Phone, preview, completed view and PDF for instances and conditional sections | done; e2e on a Pixel 7 viewport, PDF looked at [verified] |
| The language's description on the page, copied as a prompt for a chat AI; every example in it parsed by a test | done [verified] |
| Write with AI (Azure AI Foundry or any OpenAI-compatible endpoint), one fix-up round with the parser's mistakes | done; tests against a fake handler, e2e against a stand-in [verified]; against a real Azure deployment [unverified]: needs the settings in tarol-deploy (W-16) |
| Codes: the kind `scan` (typed, a hand scanner, the camera), with barcode formats; Tarol 0.1.0-preview.35 | done; parser, printer and rule tests on both sides, e2e with a typed scan [verified]; the camera on a real phone [unverified] (W-17) |
| Photos: the question `photo [range]`, several per question, kept encrypted in PostgreSQL, on the phone, in the completed view and the PDF | done; language and rule tests on both sides, PDF tests, e2e (take two, remove one, the image loads, complete, PDF) [verified]; on a real phone's camera [unverified] (W-18) |
| GxP: a changed or cleared answer, a row taken away or a photo removed needs a reason; the audit trail on the phone and in the PDF with changes (earlier answers struck through); who and when on every answer in the PDF | done; model tests (reason, retry, upcast), rule tests on both sides, report tests, e2e (cancel keeps the answer, a reason saves it, the trail, both PDFs) [verified] (W-19) |
| One scan fills several questions: `split by ";" into …`, `split GS1 / DI / JSON / URL into … (tag)`, pairs, positions; `-` and `/ ...` skip | done; parser tests (each format read and printed back, the mistakes), the phone's readers on a checklist the server wrote (GS1 in six forms, DI, pairs, JSON, URL, positions) and the server's GS1 table, e2e (a code with too few parts, then one that fills three questions; a GS1 code) [verified]; with real labels on a phone camera and a hand scanner [unverified] (W-20) |
| Corrections always in the PDF; the option adds the audit trail (`?trail=true`) | done; report tests (corrections without the trail; hiding them fails two) [verified], e2e downloads both PDFs [verified] (W-19a) |
| `unique` in a For each: a duplicate is a deviation with a note; the reference is scanned on the start form | done; parser tests, the duplicate rule on both sides with the same cases, model tests, a report test, e2e (pallet 1 with pallet 2's SSCC needs a note; a scanner's Enter moves from the reference to the name) [verified] (W-21) |
| The first format (`- Question {kind}`) removed: no v1 parser, no Convert banner, no AI conversion | done; a dash line is a mistake (parser and AI tests; disabling the rule fails both), e2e [verified] (W-22) |
| A split scan is a helper: optional unless `required` | done; parser tests (default, `optional`, `required`, both a mistake), completing without the scan, e2e hint; dropping the default fails 13 [verified] (W-20a) |
| What a text looks like: `like`, `pattern`, `expect like/pattern`, `text 6..10`, `check GS1/ISO 6346/IBAN`, `digits`, `capitals` | done; 40 shared cases decided alike by server and phone; breaking GS1, format or length fails tests on each side; seed examples; e2e [verified] (W-23) |
| The start form's reference: `Reference is like "LS-99999"` | done; parser tests, model tests (refused / started), the start form shows and refuses; dropping the guard fails the model test; e2e [verified] (W-25) |
| `unique across runs`: the server finds other runs with the answer; the phone warns and asks for a note, the PDF names the run | done; search tests (cancelled, other checklist, other question, 450 runs over pages; breaking the filter or the paging fails), PDF test, e2e [verified]; not enforced by the server (W-26, framework gap) |
| Value lists (master data): an admin page, `from Carriers` / `expect from Carriers`, copied into a run at its start | done; model tests (missing list, refused answer, a list changed after the start), lists and language tests, a fixture shared with the phone, PDF, e2e with screenshots [verified]; breaking the server's check, the copy, the missing-list guard or the phone's check fails tests [verified] |
| Tarol 0.8.0-beta.1 (W-28): versions, lockfiles, regenerated model, skill and client; WS-18 filter removed | done; 407 server tests, verify 128, e2e 9, screenshots looked at [verified] |
| Request body limit: a 100,000-character checklist is saved, previewed and drafted (W-29) | done; e2e failed with 413 before the fix [verified], `LimitsTests` fails at 300 KB [verified] |
| Operations: preview, language, AI draft and PDF in the model (W-30) | done; answers recorded per role before and after, PDFs' text the same [verified] |
| Publishing in the model; `let` for the value lists and StartRun (W-31) | done; the model tests cover each refusal, removing a guard fails one [verified] |
| Phone: hidden scan label, Enter through onscan, compact photo card; bottom menu tried (W-32) | done; bottom menu waits for the owner's decision (WS-29) |
| Dates from the run's day (`date today+14..`) and `same as` another answer | done; 20 shared cases decided alike by server and phone; the run's day in Europe/Berlin on both sides; e2e [verified] (W-24) |
| Tarol 0.8.0-beta.2 (W-33): versions, lockfiles, regenerated skill; the value lists as the tenant's `perTenant` aggregate (WS-23); the grant before the input (WS-26) | done; 420 server tests, verify 129, e2e 17 [verified]; removing `skip when` fails a model test, the start form without its text and Tarol 0.8.0-beta.1 fail e2e tests [verified]; lists saved before are carried over at start (425 server tests; tried on a PostgreSQL database of `main`'s host) [verified] |
| Host hygiene (W-34): no start without the connection string outside Development (`Workbook:InMemory` allows memory); Tarol's health endpoints, the image's health check on `/health/ready` | done; 437 server tests (the old switch fails 6), `deploy/workbook/health-check.sh` on a locally assembled image (an image that starts in memory and one that probes `/api/me` fail it), and in CI on the real image [verified]; the test site after its next deploy [unverified] |
| Offline answers (W-35): answers, clearings and photos through tarol-client's outbox; waiting and refused shown at the question; Complete waits | done; 10 unit tests on the real client and outbox (showing a refused answer as given fails one), e2e on a Pixel 7 viewport: offline, three answers, a colleague's answer meanwhile, reconnect, the refusal shows; a reload with an answer still waiting (sending past the outbox fails both); a photo that waits with its file, survives a reload and shows from the server afterwards (the outbox in memory fails it and the reload test); screenshots looked at [verified]. A real phone in a real hall [unverified] |
| Upstream suggestions gone through for 0.8.0-beta.2 (the review's WB-4) | done; each entry's state with where the framework names it: 15 done, WS-23 in part, WS-24 never a gap, 18 open, 14 of them (and the open parts of WS-23) filed in no framework repository; five limits tried again on a changed copy of the model, a value-typed default built (CS0029) [verified], the rest read in the frameworks' code [verified by reading]; new: WS-34 (an aggregate that becomes `perTenant`), WS-35 (the read models' own switch). Documentation only |
| Blue look and the app's logo (W-36) | done; the logo at the head of the menu, as favicon and home screen icon; e2e with axe on the start page and the phone's run, and a check that every icon is served (a missing one fails it); screenshots looked at [verified]. The icon on a real phone's home screen [unverified] |
| Tarol 0.8.0-beta.3 (W-37): versions and lockfiles (the model generates the same files); the outbox sends an answer given during a send (WS-32 (a)), Workbook's second `flush()` removed | done; 437 server tests, verify 141, e2e 23 [verified]; two unit tests and the new e2e test (the first answer's request held with `page.route`, a second answer given, the first let through) fail with the 0.8.0-beta.2 client in `node_modules` [verified]. A real phone on a slow network [unverified] |
| Tarol 0.8.0-beta.4, the security release (W-38): versions and lockfiles (the model generates the same files); every breaking change gone through; the texts for `Text.Nul` and `Text.Reserved`; a host with a new database and no seed starts | done; 442 server tests, four of them on PostgreSQL in a container, verify 141, e2e 27 [verified]. The new tests fail on purpose [verified]: with 0.8.0-beta.3 (a 500 for U+0000, no `projection_quarantine`), with `/elsewhere` reading past Tarol's grant, with the same tenant twice, without the fix for a new database, and three of the four new e2e tests without the texts ("Something went wrong."). A database of 0.8.0-beta.3 whose lists had stopped at a title `tdp1.typed` shows them again on 0.8.0-beta.4 [verified] |
| Roll-forward (W-39): a nightly workflow opens the pull request to a newer Tarol release | added; its `regenerate` commands run on a copy from 0.8.0-beta.4 to beta.5 [verified]; the workflow on GitHub [unverified] until its first run on `main` |

## Not yet

* **Opening the app without a network**: what waits is kept and a run in an open page goes on, but a closed browser needs the network to load the app (no service worker; WS-33). What waits is stored unencrypted and is not cleared, as there is no sign-out yet.
* **The Value lists link in the menu's Admin group**: `ScreenApp`'s `navGroups` does it and Workbook overlooked it (WS-24); the link is still at the top of the menu.
* **The open suggestions in the frameworks' own lists**: 14 of them are written down only in `docs/upstream-suggestions.md`.
* **Sign-in**: one shared test user behind the proxy's password; who checked is the typed name (W-8).
* A list of deviations across runs (per customer, per week), and search in the runs by reference.
* German texts. The interface is English (W-2).
* Integration with Tarol Atlas (W-1).
