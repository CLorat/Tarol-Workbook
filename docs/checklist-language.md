# The checklist language

A checklist is plain text: one question per line. Workers answer it on a phone; the editor shows beside the text what
they will see, and the mistakes by line. This page is also what the editor's **Copy for a chat AI** button copies, and
what **Write with AI** sends: it is the complete description of the language.

## An example

```checklist
# Arrival
> Check the truck at the dock before anything is unloaded.
Truck licence plate: text
Seal intact: yes / no, expect yes
  > A broken or missing seal: stop and call the shift lead.
  If no:
    Seal number on the delivery note: text, optional
    Shift lead informed
Load space temperature: number °C 2..7
  If deviation:
    Temperature log printed and attached

# Unloading
Pallets received: count 1..40
For each pallet:
  Pallet label: text
  Condition: ok / damaged / rejected, expect ok
    If damaged or rejected:
      What is damaged: many of wrapping / goods / pallet / labels
Documents: many of CMR / delivery note / invoice
For each document:
  Document number: text
Best before: date
Goods receipt booked in the WMS
Remarks: text, optional

If Seal intact is no:
  # Incident
  > Fill this in together with the shift lead.
  Incident number: text
  For each photo, as many as needed:
    What the photo shows: text

// a comment line is ignored
```

## Lines

| Line | Meaning |
|---|---|
| `# Title` | Starts a section. |
| `> Text` | Right below a heading: the section's introduction. Indented below a question: a note the worker reads with it. |
| `Question: kind` | A question. The text before the last colon is what the worker reads (at most 300 characters); after it, what kind of answer it takes. |
| `Question` | A line without a colon is a tick: the worker taps **Done**. |
| `If …:` | The questions indented below it show only for some answers (see below). |
| `For each …:` | The questions indented below it are asked once per pallet, document, … (see below). |
| `// …`, `<!-- …` | A comment. |

Indent with two spaces, never tabs (in the editor the Tab key writes two spaces). A line that ends in a colon must start
with `If` or `For each`.

## Kinds of answers

| Kind | The worker gives | Example |
|---|---|---|
| `check` (or no colon at all) | a tick: **Done** | `Goods dry and covered` |
| `yes / no` | Yes or No | `Seal intact: yes / no, expect yes` |
| `number [unit] [range]` | a number with a decimal point | `Temperature: number °C 2..7`, `Weight: number kg ..1200` |
| `count [range]` | a whole number from 0 | `Pallets: count 1..40` |
| `text` | a line of text | `Licence plate: text` |
| `scan [formats]` | a code: typed, typed by a hand scanner, or read with the phone's camera; it can fill other questions (`split by`, below) | `SSCC: scan`, `Pallet label: scan Code 128 / QR code` |
| `date` | a date | `Best before: date` |
| `photo [range]` | photos taken with the phone: at least 1, or as many as the range says (at most 20) | `Photo of the damage: photo`, `Photos of the load: photo 2..5` |
| `a / b / c` | one of the options (`one of a / b` works too) | `Condition: ok / damaged / rejected` |
| `many of a / b / c` | one or more of the options | `Documents: many of CMR / delivery note` |

After the kind, separated by commas:

* **A range** for a number or a count: `from..to`, `from..` or `..to`. Numbers use a decimal point (`-25.5..-18`), never a
  comma. An answer outside the range is a deviation. A count has no unit: say what is counted in the question.
* `expect x` (or `expect x / y`, `expect x or y`): the expected answers of a yes / no or a one-of question. Any other answer
  is a deviation.
* `optional`: the question may stay unanswered. Every question is required otherwise.
* **How many photos**: `photo` takes at least one, `photo 2..5` two to five, `photo ..3` up to three; with `optional`, none
  are needed. The worker takes or picks them on the phone, one after another; the completed checklist and its PDF show them.
  A photo question has no deviation and no `If` looks at it.
* **Formats** for a scan narrow the camera to some barcodes, separated by `/`: QR code, Data Matrix, Code 128, Code 39,
  Code 93, Codabar, EAN-13, EAN-8, ITF, PDF417, UPC-A, UPC-E, Aztec. Without formats the camera reads any of them. A
  scanner that types (such as a Zebra device) always works, and the code can always be typed; a scanned code saves at once.
  A scan expects nothing, so it has no deviation and no `If` looks at it.
* **One code, several answers**: `split by ";" into SSCC / Batch / Best before` after a scan cuts the code at each `;` and
  answers those questions in order (a QR code holding `340123450000000017;CH-4711;270331`). Name them by their text (or
  key), above or below; `-` leaves a part out. The separator is written in quotes, or as `comma`, `tab`, `semicolon` or
  `pipe`. The questions must be asked in the same `For each` as the scan, and be text, scan, number, count, date, yes / no or
  a choice of one. A date part may be `2027-03-31`, `20270331`, GS1's `270331` or `31.03.2027`. An empty part leaves its
  question open; a part outside what its question expects is left for the worker, who adds the note a deviation needs; a
  code with another number of parts, or a part its question can't take, saves nothing. A filled answer is changed like
  any other, with a reason.
* `#key`: the question's own key. The key normally comes from the text (`Seal intact` → `seal-intact`, umlauts written out:
  `Prüfung` → `pruefung`). Answers are stored under it, so two questions can't have the same key: give one its own key, or
  keep the key when rewording a question so that answers stay comparable.

## Deviations

A deviation is an answer outside the range or the expected answers. The phone asks for a note before it saves one, and
the server refuses a deviation without a note. Deviations are counted, marked in the list of runs and highlighted in the
PDF with their note.

## If: questions for some answers

**Below a question**, indented, `If` looks at that question's answer:

```checklist
Seal intact: yes / no
  If no:
    Seal number: text
Condition: ok / damaged / rejected, expect ok
  If damaged or rejected:
    Photo of the damage taken
Temperature: number °C 2..7
  If deviation:
    Shift lead informed
Pallets: count
  If 0:
    Why is nothing delivered: text
  If 20..:
    Second forklift booked
```

**Anywhere else**, `If` names the question it looks at, by its text (or its key), written above it:

```checklist
Delivery type: frozen / chilled / dry
Seal intact: yes / no
If Delivery type is frozen or chilled:
  Temperature: number °C
If Seal intact is not yes:
  Shift lead informed

If Delivery type is frozen:
  # Frozen goods
  Core temperature: number °C ..-18
```

* The answers: `yes`, `no`, options of a choice (`a or b`, `a / b`), `deviation`, and for a number or a count a value or a
  range (`0`, `1..5`, `10..`). `is not …` turns it around. For a `many of` question, the condition holds when any chosen
  option is one of them.
* An unanswered question meets no condition, not even `is not`.
* An `If` at the beginning of a line may hold `# headings`: whole sections that show only for that answer.
* `If` can be nested. Questions it hides don't count for completing, and their answers are not printed.

## For each: questions asked once per pallet

```checklist
Pallets received: count 1..40
For each pallet:
  Pallet label: scan Code 128 / QR code, split by ";" into SSCC / Batch
  SSCC: text
  Batch: text
  Condition: ok / damaged, expect ok
    If damaged:
      Photos of the damage: photo 1..3

Documents: many of CMR / delivery note / invoice
For each document:
  Document number: text

For each damage, as many as needed:
  What is damaged: text
```

* Right after a **count** (at the same indentation), `For each` asks its questions once per counted thing: "Pallet 1",
  "Pallet 2", …
* Right after a **choice**, once per chosen option: "CMR", "invoice", …
* Elsewhere, or with `, as many as needed`, the worker adds them on the phone with **Add damage**.
* `For each pallet in Pallets received:` names the count or the choice when it is not the question right above.
* At most 100 per `For each`, and at most three `For each` inside each other. An `If` inside a `For each` may look at the
  questions of the same pallet; questions inside a `For each` can't be looked at from outside it.

## Completing

**Complete** is offered once every required question that shows has an answer and every deviation has a note, for every
pallet and every document. The server checks this again.

## Texts in the first format

Checklists written before 2026-12-22 used `- Question {kind}` and `- when no:`. They are still read; the editor offers to
convert such a text to this format in one click, without changing the checklist.
