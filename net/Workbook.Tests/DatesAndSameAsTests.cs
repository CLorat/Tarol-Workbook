using Workbook.Language;

namespace Workbook.Tests;

/// <summary>Dates against the run's day and answers that are the same as another (W-24).</summary>
public sealed class DatesAndSameAsTests
{
    private static readonly DateOnly Day = new(2026, 12, 24);

    private static Item Question(string spec) =>
        ChecklistParser.Parse("Answer: " + spec).Definition!.Find("answer")!;

    public static TheoryData<string, string, bool> Dates { get; } = new()
    {
        { "date today+14..", "2027-01-07", false },
        { "date today+14..", "2027-01-06", true },
        { "date ..today", "2026-12-24", false },
        { "date ..today", "2026-12-25", true },
        { "date today-1..today", "2026-12-22", true },
        { "date today-1..today", "2026-12-23", false },
        { "date 2026-01-01..2026-12-31", "2027-01-01", true },
        { "date 2026-01-01..today+7", "2026-12-31", false },
        { "date", "1999-01-01", false },
    };

    [Theory]
    [MemberData(nameof(Dates))]
    public void ADateIsExpectedInItsDaysFromTheRunsDay(string spec, string value, bool deviates) =>
        Assert.Equal(deviates, ChecklistAnswers.Deviates(Question(spec), value, Day));

    [Fact]
    public void WithoutTheRunsDayARelativeBoundExpectsNothing()
    {
        Assert.False(ChecklistAnswers.Deviates(Question("date today+14.."), "2000-01-01"));
        Assert.True(ChecklistAnswers.Deviates(Question("date 2026-01-01.."), "2000-01-01"));
    }

    [Theory]
    [InlineData("2026-12-24T22:59:59+00:00", "2026-12-24")]
    [InlineData("2026-12-24T23:00:00+00:00", "2026-12-25")]
    [InlineData("2026-07-01T21:59:00+00:00", "2026-07-01")]
    [InlineData("2026-07-01T22:00:00+00:00", "2026-07-02")]
    public void TheRunsDayIsCountedInTheWarehousesTimeZone(string startedAt, string day) =>
        Assert.Equal(DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), ChecklistAnswers.DayOf(DateTimeOffset.Parse(startedAt, System.Globalization.CultureInfo.InvariantCulture)));

    private static readonly KeyValuePair<string, string>[] Given =
    [
        new("pallets", "3"), new("pallet.1.sscc", "340123450000000017"), new("pallet.2.sscc", "340123450000000024"),
        new("pallet.3.sscc-on-the-paper", "340123450000000031"), new("delivery-note", "LS-2026-04711"),
    ];

    private const string Pallets = "Pallets: count 1..\nFor each pallet:\n  SSCC: scan\n  SSCC on the paper: text, same as SSCC\nDelivery note: text\nDelivery note on the pallet: text, same as Delivery note, optional";

    // the pair's second answer is the deviation, whichever comes second; text compares without case
    public static TheoryData<string, string, bool> Pairs { get; } = new()
    {
        { "pallet.1.sscc-on-the-paper", "340123450000000017", false },
        { "pallet.1.sscc-on-the-paper", "340123450000000024", true },
        { "pallet.2.sscc-on-the-paper", "340123450000000024", false },
        { "pallet.3.sscc-on-the-paper", "anything", false },
        { "pallet.3.sscc", "340123450000000099", true },
        { "delivery-note-on-the-pallet", "ls-2026-04711", false },
        { "delivery-note-on-the-pallet", "LS-2026-04712", true },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void AnAnswerThatIsNotTheSameAsItsPairIsADeviation(string key, string value, bool deviates)
    {
        var definition = ChecklistParser.Parse(Pallets).Definition!;

        Assert.Equal(deviates, ChecklistAnswers.Deviates(definition, Given, key, value, Day));
    }

    [Fact]
    public void ThePhonesTestsDecideTheSameCases()
    {
        var path = Path.Combine(Root(), "ui", "src", "lib", "fixtures", "dates-same.json");
        var rows = new System.Text.Json.Nodes.JsonArray();
        void Add(string source, KeyValuePair<string, string>[] given, string key, string value)
        {
            var definition = ChecklistParser.Parse(source).Definition!;
            var answers = new System.Text.Json.Nodes.JsonArray();
            foreach (var (k, v) in given)
                answers.Add(new System.Text.Json.Nodes.JsonArray(k, v));
            rows.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["definition"] = System.Text.Json.Nodes.JsonNode.Parse(definition.ToJson()),
                ["answers"] = answers,
                ["day"] = Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["key"] = key,
                ["value"] = value,
                ["deviates"] = ChecklistAnswers.Deviates(definition, given, key, value, Day),
            });
        }
        foreach (var row in Dates)
            Add("Answer: " + row.Data.Item1, [], "answer", row.Data.Item2);
        foreach (var row in Pairs)
            Add(Pallets, Given, row.Data.Item1, row.Data.Item2);
        var json = rows.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";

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
    public void ADifferentPairNeedsANoteToComplete()
    {
        var definition = ChecklistParser.Parse("Delivery note: text\nOn the pallet: text, same as Delivery note").Definition!;

        Assert.False(ChecklistAnswers.IsComplete(definition, [("delivery-note", "LS-1", false), ("on-the-pallet", "LS-2", false)]));
        Assert.True(ChecklistAnswers.IsComplete(definition, [("delivery-note", "LS-1", false), ("on-the-pallet", "LS-2", true)]));
        Assert.True(ChecklistAnswers.IsComplete(definition, [("on-the-pallet", "LS-1", false), ("delivery-note", "ls-1", false)]));
        Assert.False(ChecklistAnswers.IsComplete(definition, [("on-the-pallet", "LS-1", false), ("delivery-note", "LS-2", false)]));
    }

    [Fact]
    public void ADateBeforeItsDaysNeedsANoteToComplete()
    {
        var definition = ChecklistParser.Parse("Best before: date today+14..").Definition!;

        Assert.False(ChecklistAnswers.IsComplete(definition, [("best-before", "2026-12-30", false)], day: Day));
        Assert.True(ChecklistAnswers.IsComplete(definition, [("best-before", "2027-02-01", false)], day: Day));
    }

    [Theory]
    [InlineData("Best before: date today+14..")]
    [InlineData("Produced: date ..today")]
    [InlineData("Delivered: date today-1..today")]
    [InlineData("Valid: date 2026-01-01..2026-12-31")]
    [InlineData("SSCC: scan\nSSCC on the paper: text, same as SSCC")]
    [InlineData("Pallets: count 1..\nFor each pallet:\n  SSCC: scan\n  On the paper: text, same as SSCC")]
    [InlineData("Seal: text\nSeal: text, #seal-2\nSeal on the paper: text, same as seal-2")]
    public void DatesAndSameAsAreReadAndPrintedBack(string source)
    {
        var definition = ChecklistParser.Parse(source).Definition!;

        Assert.Empty(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(source + "\n", ChecklistPrinter.Print(definition));
    }

    [Theory]
    [InlineData("Best before: date tomorrow..", "is no range of days")]
    [InlineData("Best before: date today+x..", "is no range of days")]
    [InlineData("Best before: date 2026-13-01..", "is no range of days")]
    [InlineData("Best before: date today+5..today", "starts above its end")]
    [InlineData("Best before: date 2027-01-01..2026-01-01", "starts above its end")]
    [InlineData("Best before: date in two weeks", "takes the days")]
    [InlineData("On the paper: text, same as SSCC", "No question reads \"SSCC\"")]
    [InlineData("SSCC: scan\nOn the paper: yes / no, same as SSCC", "Only a text, a scan")]
    [InlineData("Seal: yes / no\nOn the paper: text, same as Seal", "has no answer to compare")]
    [InlineData("On the paper: text, same as On the paper", "not the same as itself")]
    [InlineData("Pallets: count 1..\nFor each pallet:\n  SSCC: scan\nOn the paper: text, same as SSCC", "in another For each")]
    public void AMistakeInDatesOrSameAsSaysWhatToWrite(string source, string message)
    {
        var diagnostic = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
    }
}
