using Workbook.Language;

namespace Workbook.Tests;

/// <summary>What answers mean: which fit, which deviate, which items show, and when a run is complete.</summary>
public sealed class ChecklistAnswersTests
{
    private static readonly ChecklistDefinition Definition = ChecklistParser.Parse("""
        Plate: text
        Temperature: number °C 2..8
        Seal intact: yes / no, expect yes
          If no:
            Seal number: text
        Pallets: count
        Condition: ok / damaged, expect ok
          If deviation:
            Damage: many of wrapping / goods
        Covered
        Best before: date, optional
        """).Definition!;

    private static Item Item(string key) => Definition.Find(key)!;

    [Theory]
    [InlineData("temperature", "4.5", true)]
    [InlineData("temperature", "4,5", false)]
    [InlineData("temperature", "warm", false)]
    [InlineData("pallets", "12", true)]
    [InlineData("pallets", "-1", false)]
    [InlineData("pallets", "1.5", false)]
    [InlineData("seal-intact", "yes", true)]
    [InlineData("seal-intact", "Yes", false)]
    [InlineData("condition", "damaged", true)]
    [InlineData("condition", "broken", false)]
    [InlineData("damage", "wrapping\ngoods", true)]
    [InlineData("damage", "wrapping\nwrapping", false)]
    [InlineData("damage", "pallet", false)]
    [InlineData("covered", "done", true)]
    [InlineData("covered", "yes", false)]
    [InlineData("best-before", "2027-03-01", true)]
    [InlineData("best-before", "01.03.2027", false)]
    [InlineData("plate", "  ", false)]
    public void Fits(string key, string value, bool fits) => Assert.Equal(fits, ChecklistAnswers.Fits(Item(key), value));

    [Theory]
    [InlineData("temperature", "2", false)]
    [InlineData("temperature", "8", false)]
    [InlineData("temperature", "8.1", true)]
    [InlineData("temperature", "1.9", true)]
    [InlineData("seal-intact", "no", true)]
    [InlineData("seal-intact", "yes", false)]
    [InlineData("condition", "damaged", true)]
    [InlineData("pallets", "999", false)]
    [InlineData("temperature", "warm", false)]
    public void Deviates(string key, string value, bool deviates) => Assert.Equal(deviates, ChecklistAnswers.Deviates(Item(key), value));

    [Fact]
    public void ConditionsShowItemsForTheirAnswers()
    {
        var showing = ChecklistAnswers.Showing(Definition, new Dictionary<string, string> { ["seal-intact"] = "no", ["condition"] = "ok" })
            .Select(i => i.Key).ToList();

        Assert.Contains("seal-number", showing);
        Assert.DoesNotContain("damage", showing);
    }

    private static readonly (string, string, bool)[] AllAnswered =
    [
        ("plate", "HH-AB 123", false), ("temperature", "5", false), ("seal-intact", "yes", false), ("pallets", "12", false),
        ("condition", "ok", false), ("covered", "done", false),
    ];

    [Fact]
    public void CompleteWhenEveryRequiredItemThatShowsIsAnswered() =>
        Assert.True(ChecklistAnswers.IsComplete(Definition, AllAnswered));

    [Fact]
    public void IncompleteWhileARequiredItemIsOpen() =>
        Assert.False(ChecklistAnswers.IsComplete(Definition, AllAnswered.Where(a => a.Item1 != "covered")));

    [Fact]
    public void AnItemAConditionShowsIsRequiredToo()
    {
        var sealBroken = AllAnswered.Select(a => a.Item1 == "seal-intact" ? ("seal-intact", "no", true) : a).ToList();

        Assert.False(ChecklistAnswers.IsComplete(Definition, sealBroken));
        Assert.True(ChecklistAnswers.IsComplete(Definition, [.. sealBroken, ("seal-number", "4711", false)]));
    }

    [Fact]
    public void ADeviationNeedsANote()
    {
        var warm = AllAnswered.Select(a => a.Item1 == "temperature" ? ("temperature", "12", false) : a).ToList();

        Assert.False(ChecklistAnswers.IsComplete(Definition, warm));
        Assert.True(ChecklistAnswers.IsComplete(Definition, warm.Select(a => a.Item1 == "temperature" ? (a.Item1, a.Item2, true) : a)));
    }

    /// <summary>The checklist the phone's tests read too (ui/src/lib/fixtures/repeats.json), as the server's parser writes it.</summary>
    internal const string RepeatsSource = """
        # Unloading
        Pallets: count 1..40
        For each pallet:
          Label: scan Code 128 / QR code, unique
          Condition: ok / damaged, expect ok
            If damaged:
              Photo of the damage: text
        Documents: many of CMR / delivery note
        For each document:
          Number: text
        For each seal, as many as needed:
          Seal number: text
          If Pallets is 10..:
            Second seal: text
        If Pallets is not 1..2:
          Forklift used

        If Documents is CMR:
          # Customs
          Customs stamp: yes / no
        """;

    private static readonly ChecklistDefinition Repeats = ChecklistParser.Parse(RepeatsSource).Definition!;

    // the same cases as checklist.test.ts' "overwrites"
    [Theory]
    [InlineData("pallets", null, null, "2", null, false)]         // nothing saved yet
    [InlineData("pallets", "2", null, "2", null, false)]          // the same again
    [InlineData("pallets", "2", null, "3", null, true)]           // a count question is an answer like any other
    [InlineData("seal", "1", null, "2", null, false)]             // a row added replaces nothing
    [InlineData("seal", "2", null, "1", null, true)]              // a row taken away hides its answers
    [InlineData("pallet.1.label", "A-1", null, "A-2", null, true)]
    [InlineData("pallet.1.condition", "damaged", "torn", "damaged", "torn wrap", true)]   // the note changed
    public void ReplacingASavedAnswerNeedsAReason(string key, string? saved, string? savedNote, string value, string? note, bool overwrites) =>
        Assert.Equal(overwrites, ChecklistAnswers.Overwrites(Repeats, saved is null ? null : (saved, savedNote), key, value, note));

    // scans split into other questions, one per format, for checklist.test.ts' "split"
    internal const string SplitSource = """
        For each pallet, as many as needed:
          Pallet label: scan QR code, split by ";" into SSCC / - / Best before / Quantity / Condition
          GS1 label: scan, split GS1 into SSCC (00) / Batch (10) / Best before (15) / Weight (310n) / Quantity (37)
          DI label: scan, split DI into Part (P) / Batch (1T) / Quantity (Q) / Best before (14D)
          Pairs: scan, split by ";" and "=" into SSCC (NVE) / Batch (CH)
          JSON label: scan, split JSON into SSCC (sscc) / Batch (lot.number) / Quantity (qty)
          Link: scan, split URL into Batch (lot) / Best before (exp)
          Fixed: scan, split by positions into SSCC (1-18) / Batch (19-24) / Part (25-)
          Short: scan, split by "|" into SSCC / ...
          SSCC: text
          Batch: text
          Part: text
          Best before: date
          Weight: number kg
          Quantity: count 1..99
          Condition: ok / damaged
        """;

    // the same cases as checklist.test.ts' "duplicateOf": answers in the order given ("key=value;…"), the new answer, the earlier key
    [Theory]
    [InlineData("pallet.1.label=C-1", "pallet.2.label", "C-1", "pallet.1.label")]
    [InlineData("pallet.1.label=C-1", "pallet.2.label", " c-1 ", "pallet.1.label")]
    [InlineData("pallet.1.label=C-1", "pallet.2.label", "C-2", null)]
    [InlineData("pallet.1.label=C-1", "pallet.1.label", "C-1", null)]
    [InlineData("pallet.2.label=C-1;pallet.1.label=C-1", "pallet.2.label", "C-1", null)]
    [InlineData("pallet.2.label=C-1;pallet.1.label=C-1", "pallet.1.label", "C-1", "pallet.2.label")]
    [InlineData("document.cmr.number=7;document.delivery-note.number=7", "document.delivery-note.number", "7", null)]
    [InlineData("seal.1.seal-number=S-1", "seal.2.seal-number", "S-1", null)]
    public void AUniqueAnswerAnEarlierInstanceGaveIsADuplicate(string given, string key, string value, string? earlier)
    {
        var answers = given.Split(';').Select(p => p.Split('=')).Select(p => KeyValuePair.Create(p[0], p[1])).ToList();

        Assert.Equal(earlier, ChecklistAnswers.DuplicateOf(Repeats, answers, key, value));
        Assert.Equal(earlier is not null, ChecklistAnswers.Deviates(Repeats, answers, key, value));
    }

    [Fact]
    public void ARunCompletesWithoutTheScanThatFillsOtherQuestions()
    {
        var definition = ChecklistParser.Parse("Label: scan, split GS1 into SSCC (00) / Batch (10)\nSSCC: text\nBatch: text").Definition!;

        Assert.True(ChecklistAnswers.IsComplete(definition, [("sscc", "340123450000000017", false), ("batch", "CH-4711", false)]));
        Assert.False(ChecklistAnswers.IsComplete(definition, [("label", "(00)340123450000000017(10)CH-4711", false), ("sscc", "340123450000000017", false)]));
    }

    [Fact]
    public void ADuplicateNeedsANoteToComplete()
    {
        (string, string, bool)[] Run(bool noted) =>
            [("pallets", "2", false), ("pallet.1.label", "C-1", false), ("pallet.1.condition", "ok", false),
             ("pallet.2.label", "C-1", noted), ("pallet.2.condition", "ok", false), ("documents", "", false)];

        Assert.False(ChecklistAnswers.IsComplete(Repeats, Run(noted: false)));
        Assert.True(ChecklistAnswers.IsComplete(Repeats, Run(noted: true)));
    }

    [Theory]
    [InlineData("repeats.json", RepeatsSource)]
    [InlineData("split.json", SplitSource)]
    public void ThePhonesTestsReadTheSameChecklist(string file, string source)
    {
        var path = Path.Combine(Root(), "ui", "src", "lib", "fixtures", file);
        var json = ChecklistParser.Parse(source).Definition!.ToJson() + "\n";

        if (!File.Exists(path) || File.ReadAllText(path) != json)
        {
            File.WriteAllText(path + ".received", json);
            Assert.Fail($"{path} is not what the parser writes; compare it with {path}.received and take that over.");
        }
    }

    [Fact]
    public void ThePhoneReadsTheSameGs1Table()
    {
        var path = Path.Combine(Root(), "ui", "src", "lib", "gs1.json");
        var rows = Gs1.All.Select(a =>
            $"""  {"{"}"ai": "{a.Ai}", "title": "{a.Title}", "kind": "{a.Kind}", "length": {a.Length}, "fixed": {(a.Fixed ? "true" : "false")}{"}"}""");
        var json = "[\n" + string.Join(",\n", rows) + "\n]\n";

        if (!File.Exists(path) || File.ReadAllText(path) != json)
        {
            File.WriteAllText(path + ".received", json);
            Assert.Fail($"{path} is not the server's GS1 table; compare it with {path}.received and take that over.");
        }
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository's root (AGENTS.md) was not found.");
    }

    private static List<string> Keys(params (string Key, string Value)[] answers) =>
        ChecklistAnswers.Showing(Repeats, answers.ToDictionary(a => a.Key, a => a.Value)).Select(a => a.Key).ToList();

    [Fact]
    public void ARepeatAsksItsQuestionsOncePerInstance()
    {
        var keys = Keys(("pallets", "2"), ("pallet.2.condition", "damaged"), ("documents", "delivery note"), ("seal", "1"));

        Assert.Equal(
            ["pallets", "pallet", "pallet.1.label", "pallet.1.condition", "pallet.2.label", "pallet.2.condition",
             "pallet.2.photo-of-the-damage", "documents", "document", "document.delivery-note.number", "seal", "seal.1.seal-number"],
            keys);
    }

    [Fact]
    public void AnIfLooksAtAnotherQuestionAnywhere()
    {
        Assert.DoesNotContain("forklift-used", Keys(("pallets", "2")));
        Assert.Contains("forklift-used", Keys(("pallets", "3")));
        // unanswered: no condition holds, not even a not
        Assert.DoesNotContain("forklift-used", Keys());
        Assert.Contains("seal.1.second-seal", Keys(("pallets", "10"), ("seal", "1")));
        Assert.DoesNotContain("seal.1.second-seal", Keys(("pallets", "9"), ("seal", "1")));
    }

    [Fact]
    public void ASectionShowsForAnotherQuestionsAnswer()
    {
        Assert.DoesNotContain("customs-stamp", Keys(("documents", "delivery note")));
        Assert.Contains("customs-stamp", Keys(("documents", "CMR\ndelivery note")));
        Assert.False(ChecklistAnswers.Shows(Repeats, Repeats.Sections[1], new Dictionary<string, string>()));
    }

    [Fact]
    public void InstancesStopAtTheLimit()
    {
        var keys = Keys(("seal", "1000"));

        Assert.Equal(ChecklistAnswers.MaxInstances, keys.Count(k => k.EndsWith(".seal-number", StringComparison.Ordinal)));
        Assert.False(ChecklistAnswers.Fits(Repeats.Find("seal")!, "101"));
        Assert.True(ChecklistAnswers.Fits(Repeats.Find("seal")!, "0"));
    }

    [Theory]
    [InlineData("pallets", "pallets")]
    [InlineData("pallet.3.label", "label")]
    [InlineData("pallet.100.condition", "condition")]
    [InlineData("document.cmr.number", "number")]
    [InlineData("seal", "seal")]
    [InlineData("pallet", null)]
    [InlineData("document", null)]
    [InlineData("label", null)]
    [InlineData("pallet.0.label", null)]
    [InlineData("pallet.101.label", null)]
    [InlineData("pallet.03.label", null)]
    [InlineData("pallet.x.label", null)]
    [InlineData("seal.1.label", null)]
    [InlineData("document.invoice.number", null)]
    [InlineData("pallet.1.pallets", null)]
    [InlineData("pallet.1", null)]
    [InlineData("nothing", null)]
    public void AnAnswerKeyNamesAnItemInItsInstances(string answerKey, string? item) =>
        Assert.Equal(item, ChecklistAnswers.Resolve(Repeats, answerKey)?.Key);

    [Fact]
    public void ARunWithRepeatsIsCompleteWhenEveryInstanceIsAnswered()
    {
        (string, string, bool)[] answered =
        [
            ("pallets", "2", false), ("pallet.1.label", "A", false), ("pallet.1.condition", "ok", false),
            ("pallet.2.label", "B", false), ("documents", "delivery note", false), ("document.delivery-note.number", "1", false),
            ("forklift-used", "done", false),
        ];

        Assert.False(ChecklistAnswers.IsComplete(Repeats, answered));
        Assert.True(ChecklistAnswers.IsComplete(Repeats, [.. answered, ("pallet.2.condition", "ok", false)]));
        // a damaged pallet deviates: it needs a note and its photo
        Assert.False(ChecklistAnswers.IsComplete(Repeats, [.. answered, ("pallet.2.condition", "damaged", true)]));
        Assert.True(ChecklistAnswers.IsComplete(Repeats, [.. answered, ("pallet.2.condition", "damaged", true), ("pallet.2.photo-of-the-damage", "x", false)]));
    }
}
