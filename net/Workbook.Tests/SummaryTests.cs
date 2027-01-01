using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Tarol.Options;
using Workbook.Hosting;
using Workbook.Hosting.Pdf;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>The summary (<c>Summary:</c>, W-44): how it is written, what it calculates, where it shows.</summary>
public sealed class SummaryTests
{
    private const string Source = """
        Truck docked
        Pallets received: count
        For each pallet:
          Dock scan: scan
          Weight: number kg, optional
          Damaged: yes / no
            If yes:
              Weight lost: number kg
          Rack scan: scan
        For each remark, as many as needed:
          What: text
        Photos: photo ..5, optional

        Summary:
          Pallets: count of pallet
          Counted: sum of Pallets received
          Remarks: count of remark
          Pictures: count of Photos
          Scans: count of Dock scan
          Total: sum of Weight
          Average: average of Weight
          Lightest: lowest of Weight
          Heaviest: highest of Weight
          Lost: sum of Weight lost
          Dock to rack: time from Dock scan to Rack scan
          All: total time from Dock scan to Rack scan
          Mean: average time from Dock scan to Rack scan
          Fastest: shortest time from Dock scan to Rack scan
          Slowest: longest time from Truck docked to Rack scan
          Deviations: count of deviations
        """;

    private static readonly DateTimeOffset Start = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    // each step answers at a second after the start; a value of null clears, an answer given before is corrected
    private static RunDetails Run(string source, params (string Item, string? Value, int At)[] steps)
    {
        var answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
        var trail = new List<TrailEntry>();
        foreach (var (item, value, seconds) in steps)
        {
            var key = ItemKey.Create(item).GetValueOrThrow();
            var at = Start.AddSeconds(seconds);
            if (answers.Remove(item))
                trail.Add(new TrailEntry(TrailAction.Withdrawn, at, "kim", key, Option.None, Option.None, Option.None, Reason.Create("Typo").GetValueOrThrow()));
            if (value is null)
                continue;
            var given = AnswerValue.Create(value).GetValueOrThrow();
            answers[item] = new Answer(key, given, Option.None, false, at, "kim");
            trail.Add(new TrailEntry(TrailAction.Answered, at, "kim", key, given, Option.None, Option.None, Option.None));
        }
        var parsed = ChecklistParser.Parse(source);
        Assert.Empty(parsed.Diagnostics);
        return new RunDetails(Guid.Empty, ChecklistTitle.Create("Put-away").GetValueOrThrow(), false, Option.None,
            (Tarol.StronglyTypedId.Id<Checklist>)Guid.Empty, 1, Reference.Create("PA-1").GetValueOrThrow(), Option.None, Option.None, [], PersonName.Create("Kim").GetValueOrThrow(),
            "kim", Start, Option.None, Option.None, Option.None, Option.None, Option.None, answers.Count, 3, RunState.InProgress,
            [.. answers.Values], [], trail, parsed.Definition!.ToJson());
    }

    private static SummaryResult Line(RunDetails run, string label) => Assert.Single(ChecklistSummary.Of(run).Lines, l => l.Label == label);

    private static readonly RunDetails Two = Run(Source,
        ("truck-docked", "done", 0), ("pallets-received", "2", 1), ("remark", "1", 2),
        ("pallet.1.dock-scan", "A", 10), ("pallet.1.weight", "400.5", 11), ("pallet.1.damaged", "yes", 12), ("pallet.1.weight-lost", "2", 13),
        ("pallet.1.rack-scan", "A", 45),
        ("pallet.2.dock-scan", "B", 60), ("pallet.2.weight", "320", 61),
        // answered, then hidden again: it doesn't count
        ("pallet.2.damaged", "yes", 62), ("pallet.2.weight-lost", "50", 63), ("pallet.2.damaged", "no", 64),
        ("pallet.2.rack-scan", "B", 3965));

    [Theory]
    [InlineData("Pallets", "2")]
    [InlineData("Counted", "2")]
    [InlineData("Remarks", "1")]
    [InlineData("Pictures", "0")]
    [InlineData("Scans", "2")]
    [InlineData("Total", "720.5 kg")]
    [InlineData("Average", "360.25 kg")]
    [InlineData("Lightest", "320 kg")]
    [InlineData("Heaviest", "400.5 kg")]
    [InlineData("Lost", "2 kg")]
    [InlineData("All", "1 h 5 min")]
    [InlineData("Mean", "32 min 50 s")]
    [InlineData("Fastest", "35 s")]
    [InlineData("Slowest", "1 h 6 min")]
    [InlineData("Deviations", "3")]
    public void CalculatesALine(string label, string value) => Assert.Equal((value, (string?)null), (Line(Two, label).Value, Line(Two, label).Detail));

    [Fact]
    public void ATimeInAForEachHasOneValuePerInstance()
    {
        var line = Line(Two, "Dock to rack");

        Assert.Null(line.Value);
        Assert.Equal([new SummaryPart("Pallet 1", "35 s", null), new SummaryPart("Pallet 2", "1 h 5 min", null)], line.Parts);
    }

    [Fact]
    public void SaysWhatIsMissing()
    {
        var run = Run(Source, ("pallets-received", "3", 0), ("pallet.1.dock-scan", "A", 10), ("pallet.1.weight", "5", 11), ("pallet.1.rack-scan", "A", 20),
            ("pallet.2.rack-scan", "B", 30), ("pallet.2.dock-scan", "B", 40), ("pallet.3.dock-scan", "C", 50));

        Assert.Equal(("5 kg", "1 of 3 answered"), (Line(run, "Total").Value, Line(run, "Total").Detail));
        Assert.Equal(("10 s", "1 of 3 measured"), (Line(run, "Mean").Value, Line(run, "Mean").Detail));
        Assert.Equal([null, "Rack scan was answered first", "Rack scan: not answered"], Line(run, "Dock to rack").Parts.Select(p => p.Detail));
        Assert.Equal("—", Line(Run(Source, ("pallets-received", "0", 0)), "Total").Value);
    }

    [Fact]
    public void ACorrectedAnswerKeepsItsTimeAndAClearedOneDoesNot()
    {
        const string source = "A: text\nB: text\nSummary:\n  Took: time from A to B\n";

        Assert.Equal("10 s", Line(Run(source, ("a", "x", 0), ("b", "y", 10), ("a", "z", 500)), "Took").Value);
        Assert.Equal("10 s", Line(Run(source, ("a", "x", 0), ("b", "y", 10), ("b", "z", 500), ("b", "w", 600)), "Took").Value);
        Assert.Equal("5 min", Line(Run(source, ("a", "x", 0), ("b", "y", 10), ("b", null, 200), ("b", "y", 300)), "Took").Value);
    }

    [Fact]
    public void NumbersTooLargeToAddDoNotFail()
    {
        const string max = "79228162514264337593543950335";
        var run = Run("For each pallet, as many as needed:\n  Weight: number\nSummary:\n  Total: sum of Weight\n",
            ("pallet", "2", 0), ("pallet.1.weight", max, 1), ("pallet.2.weight", max, 2));

        Assert.Equal(("—", "the numbers are too large"), (Line(run, "Total").Value, Line(run, "Total").Detail));
    }

    [Fact]
    public void PrintsWhatItRead()
    {
        var definition = ChecklistParser.Parse(Source).Definition!;
        var again = ChecklistParser.Parse(ChecklistPrinter.Print(definition)).Definition!;

        Assert.Equal(16, definition.Summary!.Count);
        Assert.Equal(definition.Summary.Select(l => l with { Line = 0 }), again.Summary!.Select(l => l with { Line = 0 }));
        Assert.Equal(definition.Summary, ChecklistDefinition.FromJson(definition.ToJson()).Summary);
        Assert.Null(ChecklistParser.Parse("A: text").Definition!.Summary);
    }

    [Theory]
    [InlineData("count of pallets", Measure.Sum, "pallets-received", null)]
    [InlineData("count of Pallets received", Measure.Sum, "pallets-received", null)]
    [InlineData("sum of deviations", Measure.Deviations, null, null)]
    [InlineData("min of weight", Measure.Lowest, "weight", null)]
    [InlineData("MAX of Weight", Measure.Highest, "weight", null)]
    [InlineData("time from From dock to rack to Done", Measure.Time, "from-dock-to-rack", "done")]
    public void ReadsAMeasure(string written, Measure measure, string? of, string? to)
    {
        var parsed = ChecklistParser.Parse(
            $"Pallets received: count\nFor each pallet:\n  Weight: number kg\nFrom dock to rack: text\nDone\nSummary:\n  X: {written}\nAfter: text\n");

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(new SummaryLine("X", measure, of, to, 7), Assert.Single(parsed.Definition!.Summary!));
        Assert.NotNull(parsed.Definition.Find("after"));
    }

    [Theory]
    [InlineData("  Total: sum of Wait", "No question reads \"Wait\"")]
    [InlineData("  Total: sum of Plate", "is no number")]
    [InlineData("  Total: Weight", "says what is calculated")]
    [InlineData("  Total", "says what is calculated")]
    [InlineData("  Took: time from Plate", "between two questions")]
    [InlineData("  Took: time from Plate to Plate", "two different questions")]
    [InlineData("  Took: time from Plate to Picture", "takes photos")]
    [InlineData("  Took: time from Weight to Size", "different For each")]
    [InlineData("  Total: sum of Weight\nSummary:\n  More: sum of Weight", "written once already")]
    [InlineData("", "needs at least one line")]
    public void NamesAMistake(string lines, string message)
    {
        var parsed = ChecklistParser.Parse(
            $"Plate: text\nPicture: photo\nFor each pallet:\n  Weight: number\nFor each box:\n  Size: number\nSummary:\n{lines}\n");

        Assert.Null(parsed.Definition);
        Assert.Contains(message, Assert.Single(parsed.Diagnostics).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePdfHasTheSummaryAboveTheSections()
    {
        RunReport.Configure(new ConfigurationBuilder().Build());
        var zone = RunPdf.Zone(new ConfigurationBuilder().Build());

        Assert.Equal(ChecklistSummary.Of(Two).Lines.Select(l => l.Label), RunReportContent.From(Two, zone).Summary!.Select(l => l.Label));
        Assert.NotEmpty(RunReport.Write(Two, zone));
    }

    // the times as the host stores them: a correction is one step with one time
    [Fact]
    public async Task TheHostAnswersARunsSummary()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin,worker");
        await client.Change("/api/value-lists/save-value-lists", new JsonObject { ["source"] = "# Docks\n1\n" });
        var checklist = await client.Change("/api/checklists", new JsonObject { ["title"] = "Summed", ["customer"] = null, ["description"] = null });
        await client.Change($"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = "A: number kg\nB: text\nSummary:\n  Total: sum of A\n  Took: time from A to B\n" });
        await client.Release(checklist, ("a", "1"), ("b", "x"));
        var run = await client.Change("/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "R", ["performedBy"] = "Kim" });
        foreach (var (item, value, reason) in new[] { ("a", "1", null), ("b", "x", null), ("a", "2.5", "Typo") })
            await client.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = item, ["value"] = value, ["note"] = null, ["reason"] = reason });

        var lines = JsonDocument.Parse(await client.GetStringAsync($"/api/runs/{run}/summary", TestContext.Current.CancellationToken)).RootElement.GetProperty("lines");
        Assert.Equal("2.5 kg", lines[0].GetProperty("value").GetString());
        // the corrected A still came before B
        Assert.EndsWith(" s", lines[1].GetProperty("value").GetString(), StringComparison.Ordinal);

        using var other = host.As("nobody");
        using var refused = await other.GetAsync($"/api/runs/{run}/summary", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }
}
