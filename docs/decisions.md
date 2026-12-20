# Decisions

The owner's decisions and the ones made while building, newest last. A decision the owner has to take is marked **open**.

| # | Date | Decision |
|---|---|---|
| W-1 | 2026-12-19 | Workbook is its own product and repository, not linked to Tarol Atlas for now; an integration may follow. |
| W-2 | 2026-12-19 | The interface is English. |
| W-3 | 2026-12-19 | Workers fill in checklists on smartphones in the browser (no native app); admins write checklists on laptops, so the editor needs no phone layout. |
| W-4 | 2026-12-19 | A completed checklist is kept in the system (event-sourced, never changed afterwards) and can be downloaded as a PDF at any time. The PDF is generated on request from the stored run, not stored itself. |
| W-5 | 2026-12-19 | Checklists are written in an own Markdown-like language (docs/checklist-language.md), parsed by the server; the browser's preview uses the server's parser, so the preview and Publish can't disagree. |
| W-6 | 2026-12-19 | A run copies the published version's definition when it starts: publishing a new version never changes a run, and the PDF shows the version it was filled in on. |
| W-7 | 2026-12-19 | Every answer is saved as it is given (one command per answer), so a phone that loses its connection or a closed browser loses at most the answer being typed. |
| W-8 | 2026-12-19 | Until a real sign-in exists, the test site has one password at the proxy and one shared test user with both roles; who filled in a checklist is the name typed at the start (the phone remembers it). **Open**: the sign-in (e.g. Entra ID as in Atlas, or per-person accounts) before real use. |
| W-9 | 2026-12-20 | The test site runs on **Tarol Atlas's VM** (owner's choice), as its own compose stack in `/opt/atlas/workbook` behind Atlas's Caddy on the shared network `edge`, like Atlas's legacy catalogue; same secrets, same lock, own CI and deploy per repository. Replaces the own VM of 2026-12-19, which was written but never created. |
| W-10 | 2026-12-19 | Photos are deferred: the language's `Photo` type and the upload support are only in Tarol's next release (not in 0.1.0-preview.34). **Open**: take them up with that release. |
| W-11 | 2026-12-19 | The PDF is laid out with QuestPDF (owner's choice), with its bundled Lato font and never the machine's fonts, so the image needs no fonts and the same run gives the same file (the document's dates are the run's). It replaces the first release's own small PDF writer, which could print only Windows-1252 characters. |
| W-12 | 2026-12-19 | QuestPDF runs under its **Community licence** (`Workbook:QuestPdfLicense`, default `Community`; `Professional` or `Enterprise` once bought). It is free only for an organisation with annual gross revenue under USD 1M (consolidated across entities under common control), a charity, an academic institution or an OSI open-source project; never for public-sector bodies or listed companies. **Open**: the owner confirms the company that runs Workbook qualifies, or buys a licence before production use. |
| W-13 | 2026-12-20 | The test site is **check.dev.lorat.eu** on the development VM (Hetzner project *development*, `*.dev.lorat.eu`), deployed by the private repository **CLorat/tarol-deploy**, which holds the one set of secrets for every app on that VM (owner's choice: "lets create a deploy repo and have everything there"). This repository only publishes the image (`sha-<commit>`, `:main`); `deploy/staging`, `deploy.yml` and CI's deploy job are gone. Replaces W-9: Atlas's first VM was deleted with its data. |
