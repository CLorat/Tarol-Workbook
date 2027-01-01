using Workbook.Language;

namespace Workbook.Tests;

/// <summary>Value lists (W-27): their text, a question that takes its answers from one, and the values a run copies in.</summary>
public sealed class ValueListsTests
{
    private const string Lists = "# Carriers\nDHL\nDB Schenker\n// gone: Hermes\n\n# Docks\nDock 1\nDock 2\ndock 2\n";

    [Fact]
    public void ListsAreReadWithTheirValuesInOrder()
    {
        var read = ValueListsText.Read(Lists);

        Assert.Null(read.Mistake);
        Assert.Equal(["Carriers", "Docks"], read.Lists.Select(l => l.Name));
        Assert.Equal(["DHL", "DB Schenker"], read.Lists[0].Values);
        // a value twice (case ignored) is kept once
        Assert.Equal(["Dock 1", "Dock 2"], read.Lists[1].Values);
    }

    [Theory]
    [InlineData("DHL\n# Carriers\nUPS\n", "Line 1: a value comes after a list's name")]
    [InlineData("# Carriers\nDHL\n# carriers\nUPS\n", "Line 3: the list carriers is there already")]
    [InlineData("# Carriers\n# Docks\nDock 1\n", "Line 1: the list Carriers has no values")]
    [InlineData("# Carriers\nDHL\n# Docks\n", "Line 3: the list Docks has no values")]
    [InlineData("#\nDHL\n", "Line 1: say the list's name")]
    public void AMistakeInTheListsSaysItsLine(string source, string mistake)
    {
        Assert.StartsWith(mistake, ValueListsText.Read(source).Mistake, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Carrier: text, from Carriers")]
    [InlineData("Carrier: scan, expect from Carriers")]
    [InlineData("Reference is from Delivery notes\n\nPlate: text")]
    public void FromAListIsReadAndPrintedBack(string source)
    {
        var parsed = ChecklistParser.Parse(source);

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(source + "\n", ChecklistPrinter.Print(parsed.Definition!));
    }

    [Theory]
    [InlineData("Carrier: yes / no, from Carriers", "Only a text or a scan takes its answers from a value list")]
    [InlineData("Carrier: text, from", "Say which value list")]
    [InlineData("Carrier: text, from Carriers, from Docks", "one value list")]
    public void AMistakeInFromSaysWhatToWrite(string source, string message)
    {
        Assert.Contains(ChecklistParser.Parse(source).Diagnostics, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    private static Item Carrier(string source, string lists = Lists) =>
        ValueListsText.WithValues(ChecklistParser.Parse(source).Definition!, lists).Find("carrier")!;

    [Fact]
    public void ARunTakesOnlyTheListsValues()
    {
        var carrier = Carrier("Carrier: text, from Carriers");

        Assert.Equal(["DHL", "DB Schenker"], carrier.List!.Values);
        Assert.True(ChecklistAnswers.Fits(carrier, " db schenker "));
        Assert.False(ChecklistAnswers.Fits(carrier, "UPS"));
        Assert.Equal(["list"], TextChecks.Problems(carrier, "UPS"));
    }

    [Fact]
    public void AnExpectedListMakesAnotherAnswerADeviation()
    {
        var carrier = Carrier("Carrier: text, expect from Carriers");

        Assert.True(ChecklistAnswers.Fits(carrier, "UPS"));
        Assert.True(ChecklistAnswers.Deviates(carrier, "UPS"));
        Assert.False(ChecklistAnswers.Deviates(carrier, "DHL"));
    }

    [Fact]
    public void AChecklistWithoutTheValuesTakesAnyAnswer()
    {
        // the editor's preview and the published checklist: the values come with the run
        var carrier = ChecklistParser.Parse("Carrier: text, from Carriers").Definition!.Find("carrier")!;

        Assert.True(ChecklistAnswers.Fits(carrier, "UPS"));
    }

    [Fact]
    public void ListsInARepeatAndTheReferenceGetTheirValuesAndMissingOnesAreNamed()
    {
        var definition = ChecklistParser.Parse("Reference is text, from Docks\nPallets: count\nFor each pallet:\n  Carrier: text, from Carriers\n  Zone: text, from Zones\n").Definition!;

        var filled = ValueListsText.WithValues(definition, Lists);

        Assert.Equal(["Dock 1", "Dock 2"], filled.Reference!.List!.Values);
        Assert.Equal(["DHL", "DB Schenker"], filled.Find("carrier")!.List!.Values);
        Assert.Null(filled.Find("zone")!.List!.Values);
        Assert.Equal(["Zones"], ValueListsText.Missing(definition, Lists));
        Assert.Equal(["Docks", "Carriers", "Zones"], ValueListsText.Named(definition));
    }

    private static readonly string[] Sources =
    [
        Lists, "DHL\n# Carriers\nUPS\n", "# Carriers\nDHL\n# carriers\nUPS\n", "# Carriers\n# Docks\nDock 1\n", "# Carriers\nDHL\n# Docks\n",
        "#\nDHL\n", "", "  # Carriers  \r\n  DHL  \r\n",
    ];

    private static readonly (string Spec, string Value)[] Answers =
    [
        ("text, from Carriers", "DHL"), ("text, from Carriers", " dhl "), ("text, from Carriers", "UPS"), ("text, expect from Carriers", "UPS"),
        ("text, expect from Carriers", "DB Schenker"), ("scan, from Docks", "dock 2"), ("text, from Zones", "Z1"), ("text, capitals, from Carriers", "dhl"),
    ];

    [Fact]
    public void ThePhonesTestsDecideTheSameCases()
    {
        var path = Path.Combine(Root(), "ui", "src", "lib", "fixtures", "value-lists.json");
        var sources = new System.Text.Json.Nodes.JsonArray();
        foreach (var source in Sources)
        {
            var read = ValueListsText.Read(source);
            sources.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["source"] = source,
                ["mistake"] = read.Mistake,
                ["lists"] = new System.Text.Json.Nodes.JsonArray([.. read.Lists.Select(l => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = l.Name,
                    ["values"] = new System.Text.Json.Nodes.JsonArray([.. l.Values.Select(v => (System.Text.Json.Nodes.JsonNode)v)]),
                })]),
            });
        }
        var answers = new System.Text.Json.Nodes.JsonArray();
        foreach (var (spec, value) in Answers)
        {
            var definition = ValueListsText.WithValues(ChecklistParser.Parse("Answer: " + spec).Definition!, Lists);
            var item = definition.Find("answer")!;
            answers.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["spec"] = spec,
                ["item"] = System.Text.Json.Nodes.JsonNode.Parse(definition.ToJson())!["sections"]![0]!["items"]![0]!.DeepClone(),
                ["value"] = value,
                ["fits"] = ChecklistAnswers.Fits(item, value),
                ["deviates"] = ChecklistAnswers.Deviates(item, value),
            });
        }
        var json = new System.Text.Json.Nodes.JsonObject { ["sources"] = sources, ["answers"] = answers }
            .ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";

        if (!File.Exists(path) || File.ReadAllText(path) != json)
        {
            File.WriteAllText(path + ".received", json);
            Assert.Fail($"{path} is not what the server decides; compare it with {path}.received and take that over.");
        }
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory.FullName;
    }

    [Fact]
    public void ThePdfNamesTheListAnAnswerIsExpectedFrom()
    {
        var definition = ValueListsText.WithValues(ChecklistParser.Parse("Dock: text, expect from Docks").Definition!, Lists);
        var at = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        var answer = new Answer(ItemKey.Create("dock").GetValueOrThrow(), AnswerValue.Create("Dock 9").GetValueOrThrow(),
            Tarol.Options.Option.Some(Note.Create("Dock 2 was blocked").GetValueOrThrow()), true, at, "kim");
        var run = new RunDetails(Guid.Empty, ChecklistTitle.Create("Outbound").GetValueOrThrow(), false, Tarol.Options.Option.None,
            (Tarol.StronglyTypedId.Id<Checklist>)Guid.Empty, 1, Reference.Create("TO-1").GetValueOrThrow(), Tarol.Options.Option.None, Tarol.Options.Option.None, [], PersonName.Create("Kim").GetValueOrThrow(),
            "kim", at, Tarol.Options.Option.None, Tarol.Options.Option.None, Tarol.Options.Option.None, Tarol.Options.Option.None, Tarol.Options.Option.None,
            1, 1, RunState.InProgress, [answer], [], [], definition.ToJson());

        var dock = Hosting.Pdf.RunReportContent.From(run, TimeZoneInfo.Utc).Sections[0].Items.Single();

        Assert.Equal("DEVIATION (expected a value of Docks)", dock.Deviation);
    }

    [Fact]
    public void TheValuesTravelWithTheRunsDefinition()
    {
        var json = ValueListsText.WithValues(ChecklistParser.Parse("Carrier: text, from Carriers").Definition!, Lists).ToJson();

        Assert.Equal(["DHL", "DB Schenker"], ChecklistDefinition.FromJson(json).Find("carrier")!.List!.Values);
        // the published checklist keeps the name only
        Assert.DoesNotContain("values", ChecklistParser.Parse("Carrier: text, from Carriers").Definition!.ToJson(), StringComparison.Ordinal);
    }
}
