# The checklist language

Admins write a checklist as plain text in the editor (Checklists → a checklist → **Edit the checklist text**). The preview
beside it shows what a worker will see, and the mistakes by line. **Publish** makes the text the version workers fill in.
A run keeps the version it was started on, so a later change never alters a checklist that is already filled in.

The parser is `net/Workbook/Language/ChecklistParser.cs`. Its tests (`net/Workbook.Tests/ChecklistParserTests.cs`) are the
exact reference for every rule below.

## An example

```text
# Arrival
Check the truck at the dock before anything is unloaded.

- Truck licence plate {text}
- Seal intact {yes/no, expect yes}
  > A broken or missing seal: stop and call the shift lead.
  - when no:
    - Seal number on the delivery note {text, optional}
    - Shift lead informed
- Load space temperature {number °C 2..7}
  - when deviation:
    - Temperature log printed and attached

# Unloading
- Pallets received {count 1..40}
- Pallet condition {one of: ok / damaged / rejected, expect ok}
  - when damaged / rejected:
    - What is damaged {many of: wrapping / goods / pallet / labels}
- Best before {date}
- Goods receipt booked in the WMS
- Remarks {text, optional}

// a comment line is ignored, as is <!-- this -->
```

## Lines

| Line | Meaning |
|---|---|
| `# Title` | starts a section. Plain text right below the heading, before the first item, is the section's introduction. |
| `- Text {…}` | an item. `* ` works too, and so does a leading `[ ]`. The text is what the worker reads, at most 200 characters. |
| `  > Text` | a hint, shown below the item it is indented under. |
| `  - when a / b:` | indented under an item: the items indented below it show only when the item has one of these answers. |
| `  - when deviation:` | the same, for an answer outside the expected range or answers. |
| `// …`, `<!-- …` | a comment. |

Indent with spaces, never tabs. In the editor, the Tab key writes two spaces. A condition must be indented more than its
item, and the condition's items more than the condition. Conditions can be nested.

## What an item asks for: `{…}` at its end

The parts are separated by commas. An item without `{…}` is a tick.

| Kind | The worker gives | Example |
|---|---|---|
| `check` (or nothing) | a tick: **Done** | `- Goods dry and covered` |
| `yes/no` | Yes or No | `{yes/no, expect yes}` |
| `number [unit] [range]` | a number with a decimal point | `{number °C 2..7}`, `{number kg ..1200}` |
| `count [range]` | a whole number from 0 | `{count}`, `{count 1..40}` |
| `text` | a line of text | `{text}` |
| `date` | a date | `{date}` |
| `one of: a / b / c` | one option | `{one of: ok / damaged / rejected}` |
| `many of: a / b / c` | one or more options | `{many of: CMR / delivery note / invoice}` |

More parts:

* **A range**: `from..to`, `from..` or `..to`. Numbers use a decimal point (`-25.5..-18`), never a comma, because a
  comma separates the parts. A number outside the range is a deviation.
* `expect x / y`: the expected answers of a yes/no or a one-of item. Any other answer is a deviation.
* `optional`: the item may stay unanswered. Every item is required otherwise. `required` says so explicitly.
* `#key`: the item's own key. The key normally comes from the text (`Seal intact` → `seal-intact`, umlauts written out:
  `Prüfung` → `pruefung`). It is what an answer is stored under. Give a key when two items share a text, or to keep the
  answers of earlier versions comparable after rewording an item.

A count has no unit: say what is counted in the text (`- Pallets received {count}`).

## Deviations

A deviation is an answer outside the range or the expected answers. The phone asks for a note before it saves one, and
the server refuses a deviation without a note. Deviations are counted on the run, marked in the list of runs, and
highlighted in the PDF with the note. A `when deviation:` condition shows its items (e.g. "supervisor informed") only on
a deviation.

## Completing

**Complete** is offered once every required item that shows has an answer and every deviation has a note. Items hidden by
a condition do not count. An answer that a later change hid is not printed. The server checks this again (`isComplete`
in the model).
