using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Tarol.Options;
using Workbook.Hosting;
using Workbook.Hosting.Pdf;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>
/// The PDF of a filled-in checklist: what it says (<see cref="RunReportContent"/>: the items that showed, answers, deviations,
/// notes, times in Berlin) and the document QuestPDF lays out (a PDF, more pages for a long checklist, the same bytes twice).
/// </summary>
public sealed class RunReportTests
{
    static RunReportTests() => RunReport.Configure(new ConfigurationBuilder().Build());

    private static RunDetails Run(params (string Item, string Value, string? Note, bool Deviation)[] answers)
    {
        var definition = ChecklistParser.Parse("""
            # Arrival
            Load space temperature: number °C 2..7
            Seal intact: yes / no, expect yes
              If no:
                Seal number: text
            Remarks: text, optional

            # Unloading
            Pallets: count
            For each pallet:
              Label: text
            For each damage, as many as needed:
              What: text, optional

            If Seal intact is no:
              # Incident
              Incident number: text, optional
            """).Definition!.ToJson();
        var at = new DateTimeOffset(2026, 3, 2, 9, 30, 0, TimeSpan.Zero);
        return new RunDetails(Guid.Empty, ChecklistTitle.Create("Inbound – Müller GmbH").GetValueOrThrow(),
            CustomerName.Create("Müller GmbH").GetValueOrThrow(), 3, Reference.Create("MÜ-88213").GetValueOrThrow(),
            PersonName.Create("Deniz Aydin").GetValueOrThrow(), "dev", at, at.AddMinutes(20), Option.None, answers.Length,
            answers.Count(a => a.Deviation), RunState.Completed,
            answers.Select(a => new Answer(ItemKey.Create(a.Item).GetValueOrThrow(), AnswerValue.Create(a.Value).GetValueOrThrow(),
                NoteOf(a.Note), a.Deviation, at, "dev")).ToList(), [], definition);
    }

    private static Option<Note> NoteOf(string? note) =>
        note is null ? Option.None : Option.Some(Note.Create(note).GetValueOrThrow());

    private static readonly TimeZoneInfo Berlin = RunPdf.Zone(new ConfigurationBuilder().Build());

    [Fact]
    public void SaysWhatWasAnsweredWithDeviationsAndNotes()
    {
        var content = RunReportContent.From(Run(("load-space-temperature", "9.5", "Reefer off", true), ("seal-intact", "yes", null, false)), Berlin);

        Assert.Contains(new ReportField("Reference", "MÜ-88213"), content.Fields);
        Assert.Contains(new ReportField("Completed", "2026-03-02 10:50"), content.Fields);   // Berlin, an hour ahead of UTC
        Assert.Contains(new ReportField("Deviations", "1"), content.Fields);
        Assert.Equal(["Arrival", "Unloading"], content.Sections.Select(s => s.Title));
        var items = content.Sections[0].Items;
        Assert.Equal(["Load space temperature", "Seal intact", "Remarks (optional)"], items.Select(i => i.Label));
        var temperature = items[0];
        Assert.Equal("9.5 °C", temperature.Answer);
        Assert.Equal("DEVIATION (expected 2 to 7 °C)", temperature.Deviation);
        Assert.Equal("Reefer off", temperature.Note);
        Assert.Equal("2026-03-02 10:30", temperature.Stamp);
        Assert.Equal(("Yes", (string?)null), (items[1].Answer, items[1].Deviation));
        Assert.Equal(("—", false, "not answered (optional)"), (items[2].Answer, items[2].Answered, items[2].Stamp));
        Assert.Equal("Inbound – Müller GmbH · MÜ-88213 · times in Europe/Berlin", content.Footer);
    }

    [Fact]
    public void AConditionsItemShowsForItsAnswerOnly()
    {
        var shown = RunReportContent.From(Run(("seal-intact", "no", "Seal missing", true), ("seal-number", "4711", null, false)), Berlin);
        var hidden = RunReportContent.From(Run(("seal-intact", "yes", null, false), ("seal-number", "4711", null, false)), Berlin);

        var number = Assert.Single(shown.Sections[0].Items, i => i.Label == "Seal number");
        Assert.Equal((1, "4711"), (number.Depth, number.Answer));
        Assert.DoesNotContain(hidden.Sections[0].Items, i => i.Label == "Seal number");
    }

    [Fact]
    public void ARepeatPrintsAHeadingPerInstanceAndAConditionalSectionShowsForItsAnswer()
    {
        var content = RunReportContent.From(Run(("seal-intact", "no", "Seal missing", true), ("pallets", "2", null, false),
            ("pallet.1.label", "P-1", null, false), ("pallet.2.label", "P-2", null, false), ("damage", "1", null, false)), Berlin);

        Assert.Equal(["Arrival", "Unloading", "Incident"], content.Sections.Select(s => s.Title));
        var unloading = content.Sections[1].Items;
        Assert.Equal(
            [(0, "Pallets", false), (0, "Pallet 1", true), (1, "Label", false), (0, "Pallet 2", true), (1, "Label", false),
             (0, "Damage rows added", false), (0, "Damage 1", true), (1, "What (optional)", false)],
            unloading.Select(i => (i.Depth, i.Label, i.Heading)));
        Assert.Equal(["2", "P-1", "P-2", "1", "—"], unloading.Where(i => !i.Heading).Select(i => i.Answer));
    }

    [Fact]
    public void APhotoQuestionPrintsItsPhotos()
    {
        var run = Run() with
        {
            Definition = ChecklistParser.Parse("Photos of the damage: photo 1..3\nMore photos: photo, optional").Definition!.ToJson(),
        };
        var jpeg = File.ReadAllBytes(Path.Combine(Root(), "ui", "e2e", "fixtures", "damage-1.jpg"));
        var photos = new Dictionary<string, IReadOnlyList<byte[]>> { ["photos-of-the-damage"] = [jpeg, jpeg] };

        var items = RunReportContent.From(run, Berlin, photos).Sections.Single().Items;

        Assert.Equal(("2 photos", true, 2), (items[0].Answer, items[0].Answered, items[0].Photos!.Count));
        Assert.Equal(("0 photos", "no photo (optional)", 0), (items[1].Answer, items[1].Stamp, items[1].Photos!.Count));
        var text = Encoding.Latin1.GetString(RunReport.Write(run, Berlin, photos));
        Assert.Contains("/Subtype /Image", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/Subtype /Image", Encoding.Latin1.GetString(RunReport.Write(run, Berlin)), StringComparison.Ordinal);
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository's root (AGENTS.md) was not found.");
    }

    [Fact]
    public void ACancelledRunSaysWhy()
    {
        var run = Run() with { State = RunState.Cancelled, CompletedAt = Option.None, CancelReason = Option.Some(Reason.Create("Truck sent away").GetValueOrThrow()) };

        var content = RunReportContent.From(run, Berlin);

        Assert.Contains(new ReportField("Status", "Cancelled"), content.Fields);
        Assert.Contains(new ReportField("Cancelled because", "Truck sent away"), content.Fields);
    }

    [Fact]
    public void WritesAPdf()
    {
        var bytes = RunReport.Write(Run(("load-space-temperature", "9.5", "Reefer off", true)), Berlin);

        var text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-", text, StringComparison.Ordinal);
        Assert.Contains("%%EOF", text[^32..], StringComparison.Ordinal);
        Assert.Equal(1, Pages(text));
    }

    [Fact]
    public void TheSameRunGivesTheSameBytes()
    {
        var run = Run(("seal-intact", "yes", null, false));

        var bytes = RunReport.Write(run, Berlin);

        Assert.Equal(bytes, RunReport.Write(run, Berlin));
        // the document's dates are the run's (completed 09:50 UTC), not the clock's: a later download gives the same file
        Assert.Matches(@"/CreationDate\s*\(D:20260302", Encoding.Latin1.GetString(bytes));
    }

    [Fact]
    public void ALongChecklistGoesOnToMorePages()
    {
        var items = string.Join('\n', Enumerable.Range(1, 80).Select(i => $"Item {i}: text, optional"));
        var run = Run() with { Definition = ChecklistParser.Parse(items).Definition!.ToJson() };

        Assert.True(Pages(Encoding.Latin1.GetString(RunReport.Write(run, Berlin))) >= 2);
    }

    [Fact]
    public void AnUnknownLicenceStopsTheHost()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Workbook:QuestPdfLicense", "Free")]).Build();

        var error = Assert.Throws<InvalidOperationException>(() => RunReport.Configure(configuration));

        Assert.Contains("Community, Professional or Enterprise", error.Message, StringComparison.Ordinal);
    }

    // the page objects (/Type /Page, not /Pages)
    private static int Pages(string pdf) => Regex.Count(pdf, @"/Type\s*/Page(?![s\w])");
}
