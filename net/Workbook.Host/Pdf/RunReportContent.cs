using System.Globalization;
using Tarol.Options;
using Tarol.StronglyTypedId;
using Workbook.Language;

namespace Workbook.Hosting.Pdf;

/// <summary>One row of the report's header box: a label and its value.</summary>
/// <param name="Label">The label, e.g. <c>Reference</c>.</param>
/// <param name="Value">The value.</param>
public sealed record ReportField(string Label, string Value);

/// <summary>An item as the report prints it.</summary>
/// <param name="Depth">0 for an item of a section, 1 for an item a condition showed or in a repeat's instance, and so on.</param>
/// <param name="Label">The item's text, with <c>(optional)</c> for an optional item.</param>
/// <param name="Answer">The answer as a person reads it, or <c>—</c>.</param>
/// <param name="Answered">Whether the item has an answer.</param>
/// <param name="Deviation">The deviation line (<c>DEVIATION (expected 2 to 7 °C)</c>) when the answer is one.</param>
/// <param name="Note">The note that came with the answer.</param>
/// <param name="Stamp">When it was answered, or why it has no answer.</param>
/// <param name="Heading">Whether it is no question but the heading of a repeat's instance (<c>Pallet 3</c>), in <see cref="Label"/>.</param>
/// <param name="Photos">A photo question's photos (JPEG, PNG or WebP bytes), oldest first; <see langword="null"/> for another item.</param>
/// <param name="Changes">The answers it had before, struck through with why they changed, oldest first; <see langword="null"/>
/// when it never changed.</param>
public sealed record ReportItem(int Depth, string Label, string Answer, bool Answered, string? Deviation, string? Note, string Stamp,
    bool Heading = false, IReadOnlyList<byte[]>? Photos = null, IReadOnlyList<ReportChange>? Changes = null);

/// <summary>An answer that was changed or cleared (or a photo removed): what it was and why it went.</summary>
/// <param name="Was">The earlier answer as a person reads it, with its note.</param>
/// <param name="Given">When and by whom it was given (<c>2026-03-02 10:30 · kim</c>).</param>
/// <param name="Reason">Why it changed.</param>
/// <param name="Changed">When and by whom it was changed.</param>
public sealed record ReportChange(string Was, string Given, string Reason, string Changed);

/// <summary>One step of the audit trail, as the report prints it.</summary>
/// <param name="At">When, to the second in the report's zone, or <c>not recorded</c>.</param>
/// <param name="By">Who, or <c>not recorded</c>.</param>
/// <param name="Action">What happened (<c>Answered</c>, <c>Answer withdrawn</c>, …).</param>
/// <param name="Question">The question it concerns, with its instance (<c>Label · pallet 3</c>); empty for the run.</param>
/// <param name="Detail">The value given, or the reason.</param>
public sealed record ReportTrailRow(string At, string By, string Action, string Question, string Detail);

/// <summary>A section as the report prints it.</summary>
/// <param name="Title">The heading; empty for a checklist without one.</param>
/// <param name="Text">The section's introduction.</param>
/// <param name="Items">The items that showed, in order, the ones a condition showed right after their item.</param>
public sealed record ReportSection(string Title, string? Text, IReadOnlyList<ReportItem> Items);

/// <summary>
/// What the PDF of a filled-in checklist says, apart from how it looks (<see cref="RunReport"/> lays it out): the header
/// fields, every section with the items that showed and their answers, deviations with what was expected and the note.
/// Items a condition hid are left out, as the worker never saw them. Times are in the given zone.
/// </summary>
/// <param name="Title">The checklist's title.</param>
/// <param name="Fields">The header box.</param>
/// <param name="Sections">The sections.</param>
/// <param name="Footer">The line at the foot of every page.</param>
/// <param name="Trail">The audit trail, every step in order; only in a report with the audit trail.</param>
/// <param name="Test">Whether it is a test run: every page says so (W-45).</param>
/// <param name="Changed">What the completed checklist changed on the asset (W-51); <see langword="null"/> or empty without.</param>
/// <param name="Known">What was known about the asset when the run started (W-50); <see langword="null"/> or empty without.</param>
/// <param name="Summary">What the checklist's <c>Summary:</c> calculates, above the sections; empty without one.</param>
public sealed record RunReportContent(string Title, IReadOnlyList<ReportField> Fields, IReadOnlyList<ReportSection> Sections, string Footer,
    IReadOnlyList<ReportTrailRow>? Trail = null, IReadOnlyList<SummaryResult>? Summary = null, bool Test = false,
    IReadOnlyList<ReportField>? Known = null, IReadOnlyList<ReportField>? Changed = null)
{
    /// <summary>The report of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <param name="zone">The time zone of the report's times.</param>
    /// <param name="photos">The photos of each answer key (<c>pallet.3.photo-of-the-damage</c>), oldest first; none when left out.</param>
    /// <param name="trail">Whether the report ends with the audit trail. Earlier answers, struck through with why they changed, are
    /// always in it (GxP: a correction never hides what it corrects).</param>
    /// <returns>The content.</returns>
    /// <param name="elsewhere">For answers of <c>unique across runs</c> questions: the other runs that gave them (W-26).</param>
    public static RunReportContent From(RunDetails run, TimeZoneInfo zone, IReadOnlyDictionary<string, IReadOnlyList<byte[]>>? photos = null,
        bool trail = false, IReadOnlyDictionary<string, IReadOnlyList<OtherRun>>? elsewhere = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(zone);
        string Time(DateTimeOffset time) =>
            TimeZoneInfo.ConvertTime(time, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        string When(Option<DateTimeOffset> time) => time.Map(Time).GetValueOrDefault(NotRecorded);
        string Who(Option<string> user) => user.GetValueOrDefault(NotRecorded);
        string Stamp(Option<DateTimeOffset> time, Option<string> user) => $"{When(time)} · {Who(user)}";

        var definition = ChecklistDefinition.FromJson(run.Definition);
        var withdrawn = Withdrawn(definition, run.Trail, Stamp);
        var answers = run.Answers.ToDictionary(a => a.Item.Value, StringComparer.Ordinal);
        var values = answers.ToDictionary(a => a.Key, a => a.Value.Value.Value, StringComparer.Ordinal);
        var given = run.Answers.Select(a => KeyValuePair.Create(a.Item.Value, a.Value.Value)).ToList();

        List<ReportField> fields =
        [
            new("Reference", run.Reference.Value),
            .. run.AssetNumber.TryGetValue(out AssetNumber number) ? [new ReportField("Asset", $"{number.Value} ({definition.Asset?.Type})")] : Array.Empty<ReportField>(),
            new("Customer", run.Customer.Map(c => c.Value).GetValueOrDefault("—")),
            new("Checklist version", run.ChecklistVersion.ToString(CultureInfo.InvariantCulture)),
            new("Checked by", run.PerformedBy.Value),
            new("Started", Time(run.StartedAt)),
            new("Completed", run.CompletedAt.Map(Time).GetValueOrDefault("—")
                + (run.CompletedBy.TryGetValue(out string? completer) ? " · " + completer : "")),
            new("Status", run.State switch
            {
                RunState.Completed => "Completed",
                RunState.Cancelled => "Cancelled",
                _ => "In progress (not completed)",
            }),
            new("Deviations", run.Deviations.ToString(CultureInfo.InvariantCulture)),
        ];
        if (run.CancelReason.TryGetValue(out Reason reason))
            fields.Add(new("Cancelled because", reason.Value));

        var sections = definition.Sections.Where(s => ChecklistAnswers.Shows(definition, s, values)).Select(section =>
        {
            var items = new List<ReportItem>();
            var depths = new Dictionary<string, int>(StringComparer.Ordinal);
            IReadOnlyList<Instance> last = [];
            foreach (var asked in ChecklistAnswers.Showing(definition, section, values))
            {
                // a heading for each instance a question is the first of: "Pallet 3"
                var same = 0;
                while (same < last.Count && same < asked.Instances.Count && last[same] == asked.Instances[same])
                    same++;
                foreach (var instance in asked.Instances.Skip(same))
                    items.Add(new ReportItem(depths[instance.Repeat], instance.Label, "", false, null, null, "", Heading: true));
                last = asked.Instances;

                var item = asked.Item;
                if (item.Kind == ItemKind.Repeat)
                    depths[item.Key] = asked.Depth;
                if (!item.Answered)
                    continue;
                if (item.Kind == ItemKind.Photo)
                {
                    var taken = photos?.GetValueOrDefault(asked.Key) ?? [];
                    items.Add(new ReportItem(asked.Depth, item.Label + (item.Optional ? " (optional)" : ""),
                        taken.Count == 1 ? "1 photo" : $"{taken.Count} photos", taken.Count > 0, null, null,
                        taken.Count > 0 ? "" : item.Optional ? "no photo (optional)" : "no photo", Photos: taken,
                        Changes: withdrawn.GetValueOrDefault(asked.Key)));
                    continue;
                }
                answers.TryGetValue(asked.Key, out var answer);
                items.Add(new ReportItem(
                    asked.Depth,
                    (item.Kind == ItemKind.Repeat ? $"{char.ToUpperInvariant(item.Repeat!.Noun[0])}{item.Repeat.Noun[1..]} rows added" : item.Label) + (item.Optional ? " (optional)" : ""),
                    answer is null ? "—" : Shown(item, answer.Value.Value),
                    answer is not null,
                    Flags(answer is { Deviation: true }
                        ? ChecklistAnswers.DuplicateOf(definition, given, asked.Key, answer.Value.Value) is { } first
                            ? $"DEVIATION (the same as in {Where(definition, first)})"
                            : ChecklistAnswers.DiffersFrom(definition, given, asked.Key, answer.Value.Value) is { } other
                                && ChecklistAnswers.Resolve(definition, other) is { } otherItem
                                ? $"DEVIATION (not the same as {otherItem.Label}: {Shown(otherItem, answers[other].Value.Value)})"
                                : "DEVIATION" + Expected(item, ChecklistAnswers.DayOf(run.StartedAt))
                        : null, answer is null ? null : elsewhere?.GetValueOrDefault(asked.Key)),
                    NoteOf(answer),
                    answer is null ? (item.Optional || item.Kind == ItemKind.Repeat ? "not answered (optional)" : "not answered") : $"{Time(answer.At)} · {answer.By}",
                    Changes: withdrawn.GetValueOrDefault(asked.Key)));
            }
            return new ReportSection(section.Title, section.Text, items);
        }).ToList();

        // to the second: steps of the same minute keep their order for a reader
        string Second(Option<DateTimeOffset> time) => time.Map(t =>
            TimeZoneInfo.ConvertTime(t, zone).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).GetValueOrDefault(NotRecorded);
        var rows = trail
            ? run.Trail.Select(e => new ReportTrailRow(Second(e.At), Who(e.By), Action(e.Action),
                e.Item.Map(k => Question(definition, k.Value)).GetValueOrDefault(""), Detail(definition, e))).ToList()
            : null;
        return new RunReportContent(run.Title.Value, fields, sections,
            $"{run.Title.Value} · {run.Reference.Value} · times in {zone.Id}", rows, ChecklistSummary.Of(run).Lines, run.Test,
            [.. (definition.Asset?.Known ?? []).Select(k => new ReportField(k.Label, k.Shown))],
            [.. (definition.Asset?.Changed(run.AssetValues) ?? []).Select(k => new ReportField(k.Label, k.Shown))]);
    }

    /// <summary>What a report says where the run didn't record who or when (steps stored before they were).</summary>
    public const string NotRecorded = "not recorded";

    // per answer key, the answers withdrawn there (each the last one given before its withdrawal) and the photos removed
    private static Dictionary<string, List<ReportChange>> Withdrawn(ChecklistDefinition definition, IReadOnlyList<TrailEntry> trail,
        Func<Option<DateTimeOffset>, Option<string>, string> stamp)
    {
        var changes = new Dictionary<string, List<ReportChange>>(StringComparer.Ordinal);
        var given = new Dictionary<string, TrailEntry>(StringComparer.Ordinal);
        var photos = new Dictionary<Id<RunPhoto>, TrailEntry>();
        foreach (var entry in trail)
        {
            if (!entry.Item.TryGetValue(out ItemKey key))
                continue;
            switch (entry.Action)
            {
                case TrailAction.Answered:
                    given[key.Value] = entry;
                    break;
                case TrailAction.PhotoAdded when entry.Photo.TryGetValue(out Id<RunPhoto> added):
                    photos[added] = entry;
                    break;
                case TrailAction.Withdrawn when given.Remove(key.Value, out var was):
                    Add(key.Value, new ReportChange(Was(definition, was), stamp(was.At, was.By), ReasonOf(entry), stamp(entry.At, entry.By)));
                    break;
                case TrailAction.PhotoRemoved:
                    var taken = entry.Photo.TryGetValue(out Id<RunPhoto> removed) && photos.Remove(removed, out var add) ? add : null;
                    Add(key.Value, new ReportChange("Photo", taken is null ? NotRecorded : stamp(taken.At, taken.By), ReasonOf(entry),
                        stamp(entry.At, entry.By)));
                    break;
            }
        }
        return changes;

        void Add(string key, ReportChange change)
        {
            if (!changes.TryGetValue(key, out var list))
                changes[key] = list = [];
            list.Add(change);
        }
    }

    private static string ReasonOf(TrailEntry entry) => entry.Reason.Map(r => r.Value).GetValueOrDefault("no reason recorded");

    // an earlier answer as a person reads it, with its note
    private static string Was(ChecklistDefinition definition, TrailEntry entry)
    {
        var value = entry.Value.Map(v => v.Value).GetValueOrDefault("");
        var shown = entry.Item.TryGetValue(out ItemKey key) && ChecklistAnswers.Resolve(definition, key.Value) is { } item ? Shown(item, value) : value;
        return entry.Note.TryGetValue(out Note note) ? $"{shown} (note: {note.Value})" : shown;
    }

    private static string Action(TrailAction action) => action switch
    {
        TrailAction.Started => "Started",
        TrailAction.Answered => "Answered",
        TrailAction.Withdrawn => "Answer withdrawn",
        TrailAction.PhotoAdded => "Photo added",
        TrailAction.PhotoRemoved => "Photo removed",
        TrailAction.Completed => "Completed",
        TrailAction.Cancelled => "Cancelled",
        _ => action.ToString(),
    };

    private static string Detail(ChecklistDefinition definition, TrailEntry entry) => entry.Action switch
    {
        TrailAction.Answered => Was(definition, entry),
        TrailAction.Withdrawn or TrailAction.PhotoRemoved or TrailAction.Cancelled => "Reason: " + ReasonOf(entry),
        _ => "",
    };

    // the question at an answer key, with the instances it is in: "Label · pallet 3"
    private static string Question(ChecklistDefinition definition, string answerKey)
    {
        var parts = answerKey.Split('.');
        var label = definition.Find(parts[^1])?.Label ?? answerKey;
        return parts.Length == 1 ? label : $"{label} · {Where(definition, answerKey)}";
    }

    // the instances an answer key is in: "pallet 3", "pallet 1 · carton 2"
    private static string Where(ChecklistDefinition definition, string answerKey)
    {
        var parts = answerKey.Split('.');
        return string.Join(" · ", Enumerable.Range(0, parts.Length / 2)
            .Select(i => $"{definition.Find(parts[2 * i])?.Repeat?.Noun ?? parts[2 * i]} {parts[(2 * i) + 1]}"));
    }

    private static string? NoteOf(Answer? answer) =>
        answer is not null && answer.Note.TryGetValue(out Note note) ? note.Value : null;

    private static string Shown(Item item, string value) => item.Kind switch
    {
        ItemKind.Check => "Done",
        ItemKind.YesNo => value == "yes" ? "Yes" : "No",
        ItemKind.Number => item.Unit is { } unit ? $"{value} {unit}" : value,
        ItemKind.ManyOf => string.Join(", ", ChecklistAnswers.Many(value)),
        _ => value,
    };

    // the deviation, then the other runs that gave a unique-across-runs answer: "ALSO IN RUN TO-2026-0815 (2026-12-20, Kim)"
    private static string? Flags(string? deviation, IReadOnlyList<OtherRun>? others) => others is not { Count: > 0 } ? deviation
        : string.Join("; ", new[] { deviation }.Concat(others.Select(o =>
            $"ALSO IN RUN {o.Reference} ({o.StartedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, {o.PerformedBy})")).OfType<string>());

    private static string? Day(string? bound, DateOnly day) =>
        bound is null ? null : ChecklistAnswers.DayBound(bound, day)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Expected(Item item, DateOnly day) => item.Kind switch
    {
        ItemKind.Date when item.From is not null || item.To is not null => (Day(item.From, day), Day(item.To, day)) switch
        {
            ({ } from, { } to) => $" (expected {from} to {to})",
            ({ } from, null) => $" (expected {from} or later)",
            (null, { } to) => $" (expected {to} or earlier)",
            _ => "",
        },
        ItemKind.Number or ItemKind.Count => (item.Min, item.Max) switch
        {
            ({ } min, { } max) => $" (expected {N(min)} to {N(max)}{Unit(item)})",
            ({ } min, null) => $" (expected at least {N(min)}{Unit(item)})",
            (null, { } max) => $" (expected at most {N(max)}{Unit(item)})",
            _ => "",
        },
        ItemKind.YesNo or ItemKind.OneOf when item.Expect.Count > 0 => $" (expected {string.Join(" or ", item.Expect)})",
        ItemKind.Text or ItemKind.Scan when item.Format is { Expected: true } format => format.Kind switch
        {
            FormatKind.Like => $" (expected like {string.Join(" or ", format.Written)})",
            FormatKind.Exactly => $" (expected {format.Written[0]})",
            _ => $" (expected {format.Description ?? format.Pattern})",
        },
        ItemKind.Text or ItemKind.Scan when item.List is { Expected: true } list => $" (expected a value of {list.Name})",
        _ => "",
    };

    private static string Unit(Item item) => item.Unit is { } unit ? " " + unit : "";

    private static string N(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
