# Tarol Workbook

Checklists for the warehouse. Admins write them as plain text. Workers fill them in on their phones. Every completed
checklist is kept and can be downloaded as a PDF.

* **Workers** (a phone): *Start a checklist* → choose one (e.g. "Inbound – Müller GmbH chilled goods") → type the delivery
  note and your name → answer item by item. Each answer is saved at once. An answer outside what is expected asks for a
  note. Some answers show further items. **Complete** is offered once nothing required is open, then **Download PDF**.
* **Admins** (a laptop): *Checklists* → *New checklist* or *Copy a checklist* (e.g. the standard one for a new customer) →
  *Edit the checklist text*. Write it in the [checklist language](docs/checklist-language.md), check the preview and the
  mistakes, then *Save draft* and *Release for testing*. Once enough test runs are
  completed (IT sets the number under *Test runs needed*), somebody who took part in none of them releases the version
  (IT can allow a tester to do it), confirmed with a second factor or a code by e-mail. Runs keep the version they started on.
* **IT**: *Test runs needed*, and *Technical settings*: the mail server for the codes, how long people's names are kept.
* **Everyone**: *Filled-in checklists* lists the runs (open, completed), with their deviations and the PDF.

```text
# Arrival
Delivery note number: text
Seal intact: yes / no, expect yes
  If no:
    Shift lead informed
Load space temperature: number °C 2..7

# Unloading
Pallets received: count 1..40
For each pallet:
  Pallet label: text
  Condition: ok / damaged, expect ok
```

The editor shows the whole language and copies it, as a prompt, for a chat AI; with an AI configured on the server
(`Workbook:Ai`, e.g. a deployment in Azure AI Foundry) it can write the checklist itself.

Claude and Microsoft Copilot can read checklists and runs and write new ones as drafts: [docs/mcp.md](docs/mcp.md).
People sign in with Microsoft Entra ID where it is configured: [docs/sign-in.md](docs/sign-in.md).

`npm run lens -- live .` shows Workbook running beside its model, with [Tarol Lens](https://github.com/CLorat/tarol-lens): an admin and two workers
on one stage, time that stands still, photos that wait to be noted on their run, and an AI service that answers what you choose. `npm run lens -- test .`
plays the model's tests on the running host.

The test site is <https://check.dev.lorat.eu>, deployed by CLorat/tarol-deploy ([deploy/README.md](deploy/README.md)). Building and testing:
[AGENTS.md](AGENTS.md). Where the work stands: [PROGRESS.md](PROGRESS.md).

Built on [Tarol](https://github.com/CLorat/Tarol-Net): .NET 11 with event sourcing, a model in the Tarol language, Svelte 5.
