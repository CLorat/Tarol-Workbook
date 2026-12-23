using System.Globalization;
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
public sealed record ReportItem(int Depth, string Label, string Answer, bool Answered, string? Deviation, string? Note, string Stamp,
    bool Heading = false, IReadOnlyList<byte[]>? Photos = null);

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
public sealed record RunReportContent(string Title, IReadOnlyList<ReportField> Fields, IReadOnlyList<ReportSection> Sections, string Footer)
{
    /// <summary>The report of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <param name="zone">The time zone of the report's times.</param>
    /// <param name="photos">The photos of each answer key (<c>pallet.3.photo-of-the-damage</c>), oldest first; none when left out.</param>
    /// <returns>The content.</returns>
    public static RunReportContent From(RunDetails run, TimeZoneInfo zone, IReadOnlyDictionary<string, IReadOnlyList<byte[]>>? photos = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(zone);
        string Time(DateTimeOffset time) =>
            TimeZoneInfo.ConvertTime(time, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        var definition = ChecklistDefinition.FromJson(run.Definition);
        var answers = run.Answers.ToDictionary(a => a.Item.Value, StringComparer.Ordinal);
        var values = answers.ToDictionary(a => a.Key, a => a.Value.Value.Value, StringComparer.Ordinal);

        var fields = new List<ReportField>
        {
            new("Reference", run.Reference.Value),
            new("Customer", run.Customer.Map(c => c.Value).GetValueOrDefault("—")),
            new("Checklist version", run.ChecklistVersion.ToString(CultureInfo.InvariantCulture)),
            new("Checked by", run.PerformedBy.Value),
            new("Started", Time(run.StartedAt)),
            new("Completed", run.CompletedAt.Map(Time).GetValueOrDefault("—")),
            new("Status", run.State switch
            {
                RunState.Completed => "Completed",
                RunState.Cancelled => "Cancelled",
                _ => "In progress (not completed)",
            }),
            new("Deviations", run.Deviations.ToString(CultureInfo.InvariantCulture)),
        };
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
                        taken.Count > 0 ? "" : item.Optional ? "no photo (optional)" : "no photo", Photos: taken));
                    continue;
                }
                answers.TryGetValue(asked.Key, out var answer);
                items.Add(new ReportItem(
                    asked.Depth,
                    (item.Kind == ItemKind.Repeat ? $"{char.ToUpperInvariant(item.Repeat!.Noun[0])}{item.Repeat.Noun[1..]} rows added" : item.Label) + (item.Optional ? " (optional)" : ""),
                    answer is null ? "—" : Shown(item, answer.Value.Value),
                    answer is not null,
                    answer is { Deviation: true } ? "DEVIATION" + Expected(item) : null,
                    NoteOf(answer),
                    answer is null ? (item.Optional || item.Kind == ItemKind.Repeat ? "not answered (optional)" : "not answered") : Time(answer.At)));
            }
            return new ReportSection(section.Title, section.Text, items);
        }).ToList();

        return new RunReportContent(run.Title.Value, fields, sections,
            $"{run.Title.Value} · {run.Reference.Value} · times in {zone.Id}");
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

    private static string Expected(Item item) => item.Kind switch
    {
        ItemKind.Number or ItemKind.Count => (item.Min, item.Max) switch
        {
            ({ } min, { } max) => $" (expected {N(min)} to {N(max)}{Unit(item)})",
            ({ } min, null) => $" (expected at least {N(min)}{Unit(item)})",
            (null, { } max) => $" (expected at most {N(max)}{Unit(item)})",
            _ => "",
        },
        ItemKind.YesNo or ItemKind.OneOf when item.Expect.Count > 0 => $" (expected {string.Join(" or ", item.Expect)})",
        _ => "",
    };

    private static string Unit(Item item) => item.Unit is { } unit ? " " + unit : "";

    private static string N(decimal value) => value.ToString(CultureInfo.InvariantCulture);
}
