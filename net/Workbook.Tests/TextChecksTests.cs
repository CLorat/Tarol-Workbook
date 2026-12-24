using Workbook.Language;

namespace Workbook.Tests;

/// <summary>The checks of a text or a scan: formats, length, check digits, digits, capitals (W-23).</summary>
public sealed class TextChecksTests
{
    private static Item Question(string spec) =>
        ChecklistParser.Parse("Answer: " + spec).Definition!.Find("answer")!;

    // the cases both sides decide: the phone's tests read them from ui/src/lib/fixtures/text-checks.json
    public static TheoryData<string, string, bool> Cases { get; } = new()
    {
        { "text, like \"AA-9999\"", "GR-4711", true },
        { "text, like \"AA-9999\"", "gr-4711", true },
        { "text, like \"AA-9999\"", " GR-4711 ", true },
        { "text, like \"AA-9999\"", "GR4711", false },
        { "text, like \"AA-9999\"", "GR-471", false },
        { "text, like \"AA-9999\" / \"AAA-999\"", "MÜL-123", true },
        { "text, like \"LS-*\"", "LS-anything at all", true },
        { "text, like \"9999 AA\"", "1234   AB", true },
        { "text, like \"##-9\"", "A1-2", true },
        { "text, like \"A.9\"", "AX9", false },
        { "text, like \"\\A9\"", "A9", true },
        { "text, like \"\\A9\"", "B9", false },
        { "text, pattern \"LS-\\d{5}(-\\d)?\" (LS- and five digits)", "LS-12345-1", true },
        { "text, pattern \"LS-\\d{5}(-\\d)?\" (LS- and five digits)", "LS-12345-", false },
        { "text, pattern \"[0-9]{2,4}\"", "123", true },
        { "text, pattern \"a|b\"", "ab", false },
        { "text 6..10", "12345", false },
        { "text 6..10", "123456", true },
        { "text 6..10", "12345678901", false },
        { "text 18", "Ä23456789012345678", true },
        { "text ..3", "abcd", false },
        { "text, digits", "0815", true },
        { "text, digits", "08 15", false },
        { "text, capitals", "AB-12", true },
        { "text, capitals", "Ab-12", false },
        { "scan, check GS1", "340123450000000017", true },
        { "scan, check GS1", "340123450000000018", false },
        { "scan, check GS1", "4006381333931", true },
        { "scan, check GS1", "4006381333932", false },
        { "text, check ISO 6346", "CSQU3054383", true },
        { "text, check ISO 6346", "CSQU3054384", false },
        { "text, check ISO 6346", "MSCU 1234565", false },
        { "text, check IBAN", "DE89 3704 0044 0532 0130 00", true },
        { "text, check IBAN", "DE89 3704 0044 0532 0130 01", false },
        { "text, expect like \"AA-9999\"", "foreign 12", true },
        { "text, expect pattern \"LS-[0-9]{5}\" (LS- and five digits)", "LS-123", true },
        { "text, expect pattern \"LS-[0-9]{5}\" (LS- and five digits)", "ls-12345", true },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnAnswerFitsTheChecksItsQuestionSays(string spec, string value, bool fits) =>
        Assert.Equal(fits, ChecklistAnswers.Fits(Question(spec), value));

    [Fact]
    public void ThePhonesTestsDecideTheSameCases()
    {
        var path = Path.Combine(Root(), "ui", "src", "lib", "fixtures", "text-checks.json");
        var rows = new System.Text.Json.Nodes.JsonArray();
        foreach (var row in Cases)
        {
            var (spec, value) = (row.Data.Item1, row.Data.Item2);
            var definition = ChecklistParser.Parse("Answer: " + spec).Definition!;
            var item = definition.Find("answer")!;
            rows.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["spec"] = spec,
                ["item"] = System.Text.Json.Nodes.JsonNode.Parse(definition.ToJson())!["sections"]![0]!["items"]![0]!.DeepClone(),
                ["value"] = value,
                ["fits"] = ChecklistAnswers.Fits(item, value),
                ["deviates"] = ChecklistAnswers.Deviates(item, value),
            });
        }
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
    public void AnExpectedFormatSavesAnotherAnswerAsADeviation()
    {
        var item = Question("text, expect like \"AA-9999\"");

        Assert.True(ChecklistAnswers.Fits(item, "foreign 12"));
        Assert.True(ChecklistAnswers.Deviates(item, "foreign 12"));
        Assert.False(ChecklistAnswers.Deviates(item, "GR-4711"));
    }

    [Theory]
    [InlineData("Trailer: text, like \"AA-9999\" / \"AAA-999\"")]
    [InlineData("Trailer: text, expect like \"AA-9999\"")]
    [InlineData("Delivery note: text, pattern \"LS-\\d{5}(-\\d)?\" (LS- and five digits)")]
    [InlineData("Delivery note: text, expect pattern \"LS-\\d{2,5}\"")]
    [InlineData("Delivery note: text, pattern \"LS-[0-9]{4}-[0-9]{5}\" (LS-, the year and five digits), optional")]
    [InlineData("Seal: text 6..10, digits")]
    [InlineData("Seal: text 8, capitals")]
    [InlineData("Seal: text ..35")]
    [InlineData("Container: text, check ISO 6346, capitals")]
    [InlineData("SSCC: scan, check GS1, optional")]
    public void TheChecksAreReadAndPrintedBack(string line)
    {
        var definition = ChecklistParser.Parse(line).Definition!;

        Assert.Equal(line + "\n", ChecklistPrinter.Print(definition));
    }

    [Theory]
    [InlineData("Plate: text, like AA-9999", "Masks are in double quotes")]
    [InlineData("Plate: text, like \"AA\" / AA", "Masks are in double quotes")]
    [InlineData("Plate: text, like \"AA\", like \"9\"", "one format")]
    [InlineData("Plate: text, pattern LS", "A pattern is in double quotes")]
    [InlineData("Plate: text, pattern \"(?=LS)LS\"", "only (?:")]
    [InlineData("Plate: text, pattern \"(a)\\1\"", "escapes only special characters")]
    [InlineData("Plate: text, pattern \"\\-\"", "escapes only special characters")]
    [InlineData("Plate: text, pattern \"[a\"", "can't be read")]
    [InlineData("Plate: text, check Luhn", "is no check digit")]
    [InlineData("Plate: number, digits", "Only a text or a scan")]
    [InlineData("Plate: yes / no, like \"A\"", "Only a text or a scan")]
    [InlineData("Plate: text 1.5", "is no length")]
    [InlineData("Plate: text 8..4", "starts above its end")]
    [InlineData("Plate: text long", "is no length")]
    [InlineData("Plate: text 6 10", "takes its length")]
    public void AMistakeInAChecksSaysWhatToWrite(string source, string message)
    {
        var diagnostic = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACommaInsideQuotesBelongsToThePattern() =>
        Assert.Equal("[0-9]{2,4}", Question("text, pattern \"[0-9]{2,4}\", optional").Format!.Pattern);

    [Fact]
    public void AMaskBecomesAPatternBothSidesRead() =>
        Assert.Equal(@"\p{L}\p{L}-[0-9][0-9][0-9][0-9]|A\.[\p{L}0-9] +.*",
            TextChecks.MaskPattern(["AA-9999", "\\A.# *"]));
}
