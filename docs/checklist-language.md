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

Summary:
  Pallets: count of pallets
  Load space temperature: max of Load space temperature
  Deviations: count of deviations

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
| `Summary:` | The lines indented below it are calculated for the report (see below). |
| `// …`, `<!-- …` | A comment. |

Indent with two spaces, never tabs (in the editor the Tab key writes two spaces). A line that ends in a colon must start
with `If` or `For each`, or be `Summary:`.

## Kinds of answers

| Kind | The worker gives | Example |
|---|---|---|
| `check` (or no colon at all) | a tick: **Done** | `Goods dry and covered` |
| `yes / no` | Yes or No | `Seal intact: yes / no, expect yes` |
| `number [unit] [range]` | a number with a decimal point | `Temperature: number °C 2..7`, `Weight: number kg ..1200` |
| `count [range]` | a whole number from 0 | `Pallets: count 1..40` |
| `text [length]` | a line of text; a length in characters: `6..10`, `18`, `..35` | `Licence plate: text`, `Seal number: text 6..12` |
| `scan [formats]` | a code: typed, typed by a hand scanner, or read with the phone's camera; it can fill other questions (`split by`, below) | `SSCC: scan`, `Pallet label: scan Code 128 / QR code` |
| `date [days]` | a date; the days it is expected in, counted from the run's day | `Best before: date`, `Best before: date today+14..` |
| `photo [range]` | photos taken with the phone: at least 1, or as many as the range says (at most 20) | `Photo of the damage: photo`, `Photos of the load: photo 2..5` |
| `a / b / c` | one of the options (`one of a / b` works too) | `Condition: ok / damaged / rejected` |
| `many of a / b / c` | one or more of the options | `Documents: many of CMR / delivery note` |

After the kind, separated by commas:

* **A range** for a number or a count: `from..to`, `from..` or `..to`. Numbers use a decimal point (`-25.5..-18`), never a
  comma. An answer outside the range is a deviation. A count has no unit: say what is counted in the question.
* **Days** for a date: `today+14..` (at least 14 days after the run's day: minimum shelf life), `..today` (not after it: a
  production date), `today-1..today` (yesterday or today), or days as written (`2026-01-01..2026-12-31`), also mixed. The
  run's day is the day it was started, in the warehouse's time zone (Europe/Berlin). A date outside is a deviation; the
  phone and the PDF say which days were expected ("2027-01-07 or later").
* `same as Question`: the answer is expected to be the other question's answer (in the same pallet when both are in a
  `For each`; the other question may also be outside it). `Pallets received: count, same as Pallets as per delivery note`,
  `SSCC on the paper: text, same as SSCC`. Whichever of the two is answered second is the deviation when they differ: the
  phone says “Not the same as SSCC (340…)”, the worker checks again or keeps it with a note, and the PDF says what the other
  answer was. Text compares without case and surrounding spaces, a number by its value. For a text, a scan, a number, a count
  or a date.
* `at least Mileage`, `at most Mileage + 5000`, `same as known Licence plate`: the answer is expected to fit what is known about the
  asset; see *The asset it is about*.
* `expect x` (or `expect x / y`, `expect x or y`): the expected answers of a yes / no or a one-of question. Any other answer
  is a deviation.
* `optional`: the question may stay unanswered. Every question is required otherwise, except a scan that fills other
  questions (`split`), which is a helper unless it says `required`.
* `unique`: in a `For each`, every instance's answer differs (`SSCC: scan, unique`: no two pallets with one SSCC). An answer
  an earlier instance gave already is a deviation: the phone says which (“Pallet 2 has this answer already”), and the worker
  scans again or keeps it with a note; the PDF says “the same as in pallet 2”. Text compares without case and surrounding
  spaces, a number by its value. For a text, a scan, a number, a count or a date.
* `unique across runs`: no other run of the checklist gave this answer (an SSCC that left the dock already, a delivery
  note checked before). The server searches the checklist's other runs, cancelled ones left out; the phone warns while the
  worker types or scans (“Run TO-2026-0815 (2026-12-20, Kim) has this answer already”) and asks for a note, and the PDF
  names the run (“ALSO IN RUN …”). In a `For each` the run's own pallets differ too, as with `unique`. Unlike the other
  checks the server can't refuse such an answer without a note (other runs are read after the answer is stored), so it is
  not counted as a deviation.
* **How many photos**: `photo` takes at least one, `photo 2..5` two to five, `photo ..3` up to three; with `optional`, none
  are needed. The worker takes or picks them on the phone, one after another; the completed checklist and its PDF show them.
  A photo question has no deviation and no `If` looks at it.
* **Formats** for a scan narrow the camera to some barcodes, separated by `/`: QR code, Data Matrix, Code 128, Code 39,
  Code 93, Codabar, EAN-13, EAN-8, ITF, PDF417, UPC-A, UPC-E, Aztec. Without formats the camera reads any of them. A
  scanner that types (such as a Zebra device) always works, and the code can always be typed; a scanned code saves at once.
  A scan expects nothing, so it has no deviation and no `If` looks at it.
* **Checks of a text or a scan**: see *What a text looks like* below: `like "AA-9999"`, `pattern "…"`, `check GS1`,
  `digits`, `capitals`.
* **One code, several answers**: a scan can fill other questions from the code it reads; see *One scan fills several questions* below.
* `#key`: the question's own key. The key normally comes from the text (`Seal intact` → `seal-intact`, umlauts written out:
  `Prüfung` → `pruefung`). Answers are stored under it, so two questions can't have the same key: give one its own key, or
  keep the key when rewording a question so that answers stay comparable.

## What a text looks like

A text or a scan can say what its answer looks like. The server checks every answer; the phone says the same before it
saves.

| Write | The answer | Example |
|---|---|---|
| `like "AA-9999"` | has this shape; several shapes with `/` | `Trailer number: text, like "AA-9999" / "AAA-999"` |
| `pattern "…" (what it means)` | matches the regular expression; the worker reads what is in brackets | `Delivery note: text, pattern "LS-[0-9]{4}-[0-9]{5}" (LS-, the year and five digits)` |
| `text 6..10` | has 6 to 10 characters (`text 18`: exactly 18, `text ..35`: at most 35) | `Seal number: text 6..12` |
| `check GS1` | carries a right check digit: `GS1` (SSCC, GTIN, GLN), `ISO 6346` (container numbers), `IBAN` | `SSCC: scan, check GS1` |
| `digits` | is digits only; the phone shows a number keyboard | `Order number: text, digits` |
| `capitals` | is in capitals; the phone writes it so | `Seal number: text, capitals` |

* **Allowed or expected.** `like` and `pattern` refuse another answer: the worker has to fix it (a typo in a trailer number).
  `expect like` and `expect pattern` take it as a deviation with a note (a foreign trailer, another supplier's format):
  `Truck licence plate: text, expect pattern "\p{L}{1,3}-\p{L}{1,2} [0-9]{1,4}" (a German plate)`. Length, check digits,
  `digits` and `capitals` always refuse.
* **Masks**: `A` is a letter, `9` a digit, `#` either, `*` anything (also nothing), a space one or more spaces; `\` before
  a character means that character (`"\A9"`: an A and a digit). Everything else stands for itself.
* **Patterns** match the whole answer, without its surrounding spaces; capitals don't matter (with `capitals` they are
  written for the worker). Write digits as `[0-9]`; `\d`, `\w`, `\s`, `\b`, `\p{L}`, groups `(…)` and `(?:…)`, `|`, `?`,
  `*`, `+` and `{2,5}` work. A pattern can't look ahead or back or refer to a group (`\1`), so it can't hang the server;
  escape only special characters (`\.`, `\(`), never letters or `-`.
* A comma inside the quotes or the brackets belongs to the pattern or its meaning.

## Answers from a value list

Some answers come from the warehouse's master data: the carriers it works with, its docks, article numbers. An admin keeps
them under **Value lists**, as one text: `# Carriers` starts a list, every line after it is one value, empty lines and lines
starting with `//` are skipped.

```
# Carriers
DHL Freight
DB Schenker

# Docks
Dock 1
Dock 2
```

A text or a scan takes its answers from a list with `from`, or only expects them with `expect from`:

```
Carrier: text, from Carriers
Loading dock: text, expect from Docks, optional
```

* `from Carriers`: another answer is refused, case and surrounding spaces ignored. The phone offers the list's values while
  the worker types.
* `expect from Docks`: another answer is a deviation, which needs a note; the PDF says which list was expected.
* A run copies the values its checklist needs when it starts, so a run reads the same however a list changes later. A
  changed list reaches the runs started after it, and no checklist has to be tested and released again.
* A checklist that names a list the lists don't have can't be started; the worker reads that an admin adds it. The editor
  doesn't check list names, since the lists change on their own.
* `Reference is text, from Delivery notes` works too.

The lists' mistakes show with their line while the admin types, and the server refuses the same: a value before the first
list's name, a name used twice, a list without values. A value written twice is kept once.

## The reference on the start form

Before a run starts, the worker types or scans the delivery's reference. A line of its own, not indented, says what it looks
like:

```
Reference is pattern "LS-[0-9]{4}-[0-9]{5}" (LS-, the year and five digits)
```

It takes what a text takes (*What a text looks like*): `like "MÜ-99999"`, `pattern "…" (what it means)`, a length
(`Reference is text 6..12`), `check GS1`, `digits`, `capitals`, or `scan Code 128` for the camera. The start form shows the
rule and refuses another reference, and so does the server; nothing is only expected, as a run without its reference can't
start. Once per checklist; without the line any reference goes. A question called Reference (`Reference: text`) stays a
question.

## The asset it is about

A checklist for something the warehouse checks again and again, a trailer or a forklift, says which type of asset it is about, on
a line of its own, not indented, once:

```
Asset is Trailer, show Mileage / Next inspection / Remarks
```

* The types and their fields are defined in the app, under Assets. Case is ignored.
* The start form asks which trailer: the worker types or scans its number, or taps it. Only one that is in use can be chosen.
* The run shows what is known about it above the questions, and the PDF prints it. The run copies the values when it starts, so
  it reads the same however the trailer changes later.
* After `show` come the fields by their labels, with a space on both sides of each `/`; they show in that order, and one that is
  empty says so. Without `show` (`Asset is Trailer`), everything that is filled in shows.
* A checklist that names a type or a field there isn't can't be started; the worker reads why. The editor doesn't check these
  names, since an admin changes them on their own.
* `updates` after a question's kind takes its answer over to the asset as soon as the checklist is completed:
  `Mileage read: number km, updates Mileage`, `Trailer is now: free / rented, updates Status`. The next checklist on the trailer
  shows the new value, the asset's history names the checklist it comes from, and an admin can correct it there.
  * The answer replaces what was there, a text too. A question without an answer, or one that didn't show, changes nothing. A test
    run and a cancelled checklist change nothing.
  * The question fits the field: yes / no for yes or no, a number or a count for a number, a date for a date, one of some choices
    for a choice or a text, a text or a scan for a text. Otherwise the checklist can't be started, and the worker reads why.
  * A number outside the field's limits, or a choice the field doesn't have, is taken over and shows on the asset as something to do.
  * One question updates a field, and it isn't asked in a For each. It needs the line `Asset is …`.
* **An answer compared with what is known** (a deviation otherwise: the worker corrects it, or keeps it with a note):
  * `at least Mileage` and `at most Mileage`, for a number, a count or a date: `Mileage read: number km, at least Mileage, updates
    Mileage`. With spaces around it, `+` or `-` adds to the known value, for a date in days: `at most Mileage + 5000` finds a digit too
    many, `Next inspection: date, at least Next inspection + 1` a date that was only copied.
  * `same as known Licence plate`, for a yes / no, one of some choices, a text, a scan, a number, a count or a date. A text compares
    without case and surrounding spaces.
  * It is the value from the start of the run. A field that is empty or no longer used expects nothing. The question fits the field as
    with `updates`, and a field there isn't stops the start.
  * A range can say the other end: `number km ..900000, at least Mileage`.
* A question that `updates` a field is expected to be what the field takes, its limits or its pattern, where the question says nothing
  itself. `If deviation:` below it needs something the question says, though.
* `Damage on the trailer: damages` asks about the asset's damages, once in a checklist, on a line of its own kind:
  * One question for each damage that is open when the run starts, with its photos: `as known`, `worse` or `repaired`. `worse` is a
    deviation; its note says how it got worse, and it takes photos (optional).
  * Then whether there is a new one (a deviation too), how many, and for each one where and what, with 1 to 10 photos.
  * When the checklist is completed, the asset has the new damages, the worse ones say how, and a repaired one is no longer asked
    about. It stays on the asset's page, and an admin corrects a damage there, adds one, or says it isn't repaired after all.
  * It takes nothing more (no `optional`, no `expect`), and nothing can depend on it. A note below it shows at the new ones.
  * A checklist without this line shows the open damages with what is known about the asset, whatever `show` names.
* A question that starts the same takes its colon: `Asset is clean: yes / no`.

## Deviations

A deviation is an answer outside the range, the expected answers, the expected days or the expected format, a unique
question's answer another pallet gave, or an answer that is not the same as its pair. The phone asks for a note before it saves one, and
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

## One scan fills several questions

A label often holds several values in one code: the SSCC, the batch and the best before. `split … into …` after a scan reads
them and answers the questions it names, so the worker scans once:

```checklist
For each pallet, as many as needed:
  Pallet label: scan QR code, split by ";" into SSCC / - / Best before / ...
  GS1 label: scan Data Matrix / Code 128, split GS1 into SSCC (00) / Batch (10) / Best before (15) / Net weight (310n)
  Odette label: scan, split DI into Part number (P) / Batch (1T) / Quantity (Q)
  Supplier code: scan, split by ";" and "=" into SSCC (NVE) / Batch (CH)
  SSCC: text
  Batch: text
  Best before: date
  Net weight: number kg
  Part number: text, optional
  Quantity: count, optional
```

| Written | The code holds | Example code |
|---|---|---|
| `split by ";" into A / B / C` | parts in order, cut at a separator | `340123450000000017;CH-4711;270331` |
| `split by ";" and "=" into A (NVE) / B (CH)` | named values: name, joiner, value; any order, names in any case | `NVE=340123450000000017;CH=CH-4711` |
| `split GS1 into A (00) / B (10) / C (15)` | GS1 application identifiers (GS1-128, GS1 DataMatrix, GS1 QR) | `(00)340123450000000017(10)CH-4711(15)270331` |
| `split DI into A (P) / B (1T) / C (Q)` | ANSI MH10.8.2 data identifiers (ISO/IEC 15434; VDA, Odette and other automotive labels) | `[)>␞06␝P4711␝1TCH-4711␝Q24␞␄` |
| `split JSON into A (sscc) / B (lot.number)` | a JSON object's values, a nested one by its dotted path | `{"sscc":"3401…","lot":{"number":"CH-4711"}}` |
| `split URL into A (lot) / B (exp)` | a link's parameters | `https://supplier.example/p?lot=CH-4711&exp=2027-03-31` |
| `split by positions into A (1-18) / B (19-24) / C (25-)` | fixed positions, counted from 1; `25-` to the end | `340123450000000017CH4711P-99` |

* **The questions** are named by their text (or key), above or below the scan, and must be asked in the same `For each` as the
  scan. A split fills text, scan, number, count, date, yes / no and a choice of one.
* **A helper**: a scan that fills other questions is optional itself. When a label can't be read, the worker answers the
  questions by hand and can still complete; they stay required as written. Write `required` after the split when the code
  itself must be saved too.
* **Where the value is** comes in parentheses after the question, for every format but a split by a separator.
* **Skip what you don't need**: in a split by a separator, `-` leaves one part out and a closing `/ ...` leaves out every part
  after the last one named (the code may then have more parts). In the other formats, a value you don't name is skipped.
* **Separators** are written in quotes (`";"`, `"|"`), or as a word: `semicolon`, `comma`, `tab`, `pipe`, `space`, `newline`,
  `colon`, `equals`, `gs` (the GS character). A comma has to be the word `comma` (a comma separates the spec's parts).
* **GS1** reads the brackets form, raw data with the GS (FNC1) separator after a value of no fixed length (as camera scanning
  and most hand scanners deliver it, with or without the symbology identifier `]d2`, `]C1`, `]Q3`; `␝` or `<GS>` also stand
  for GS), an ISO/IEC 15434 envelope, and a GS1 Digital Link (`https://id.gs1.org/00/…/10/…?15=…`). It knows the usual AIs:
  00 SSCC, 01 GTIN, 02 content, 10 batch, 11 production date, 13 packing date, 15 best before, 16 sell by, 17 expiry, 21 serial,
  30 and 37 counts, 310n–336n measures (net weight in kg 310n, gross weight 330n, …), 400–427 order, location and origin,
  7001–7023, 710–715 (national health numbers), 8001–8200 and the internal 90–99. A date AI fills a date (or text), a measure a
  number, a count a count or a number; the measure's last digit is its decimals, so write it `310n` (or with any digit).
* **Dates** in a code may be `2027-03-31`, `20270331`, GS1's `270331` (day 00: the month's last day) or `31.03.2027`.
* **What the worker sees**: the scan's card says which questions the code fills. One scan saves the code and each value as an
  answer of its own (the trail shows each). An empty or missing value leaves its question open; a value outside what its
  question expects is left for the worker, who adds the note a deviation needs. A code that isn't in the format, holds none of
  the values, has the wrong number of parts or a value its question can't take saves nothing and says why. Changing answers a
  scan filled asks for one reason, as any change does.
* A hand scanner that types (keyboard wedge) must send the GS character for raw GS1 or data identifiers, and saves at the first
  line break; scanning with the phone's camera keeps both.

## For each: questions asked once per pallet

```checklist
Pallets received: count 1..40
For each pallet:
  Pallet label: scan Code 128 / QR code, split by ";" into SSCC / Batch
  SSCC: text, unique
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

## Summary: what the report calculates

```checklist
Pallets received: count 1..40
For each pallet:
  Dock scan: scan
  Weight: number kg
  Spot check: number °C 2..7, optional
  Rack scan: scan

Summary:
  Pallets: count of pallets
  Total weight: sum of Weight
  Coldest spot check: min of Spot check
  Warmest spot check: max of Spot check
  Dock to rack: time from Dock scan to Rack scan
  Longest dock to rack: longest time from Dock scan to Rack scan
  Deviations: count of deviations
```

`Summary:` stands on its own line, not indented, once, anywhere in the checklist. Each line below it is what the reader sees,
a colon, and what is calculated. The worker reads the summary with the whole report before completing, and it stands at the
top of the PDF.

| Write | Calculates |
|---|---|
| `count of pallets` | how many there are of a `For each pallet` |
| `count of Question` | how many answers it has (a photo question: photos); for a count, the number counted, over all pallets |
| `count of deviations` | how many answers deviate (`sum of deviations` is the same) |
| `sum of Question` | a number's or a count's answers added up, over all pallets |
| `average of`, `min of` (or `lowest of`), `max of` (or `highest of`) | their average (rounded to two decimals), the lowest, the highest |
| `time from Question to Question` | the time between the two answers; in a `For each`, one per pallet |
| `total time from … to …`, `average time …`, `shortest time …`, `longest time …` | one value over all pallets |

* Questions are named by their text (or key), above or below. Both questions of a time are in the same `For each`, or one is
  outside it (`time from Truck docked to Rack scan`).
* Only questions that show count. When answers are missing, the summary says so ("11 of 12 answered") and calculates the rest.
* A time counts from when each answer was saved **on the server**. Without a network, answers wait on the phone and get the time
  they are sent, so a time measured in a hall without reception can be wrong. A corrected answer keeps the time it was first
  given; one that was cleared and answered again counts from the new answer.

## Completing

**Complete** is offered once every required question that shows has an answer and every deviation has a note, for every
pallet and every document. It opens the report, the summary first and then every answer; **Complete now** at its end completes
the checklist, **Back to the questions** goes on answering. The server checks this again.
