using Workbook.Language;

namespace Workbook.Tests;

/// <summary>The checklist language: what a text becomes, and every mistake the parser names, at its line.</summary>
public sealed class ChecklistParserTests
{
    private const string Inbound = """
        # Arrival
        > Check the truck before it is unloaded.
        Truck licence plate: text
        Load space temperature: number °C 2..8
          > Out of range: call the shift lead before unloading.
        Seal intact: yes / no, expect yes
          If no:
            Seal number: text
            Photo taken by the shift lead
        Delivery note checked

        # Unloading
        Pallets received: count 1..40
        For each pallet:
          Pallet label: scan Code 128 / QR code
          Condition: ok / damaged / rejected, expect ok
            If damaged or rejected:
              What is damaged: many of wrapping / goods / pallet
        Best before: date, optional, #bbd

        If Seal intact is no:
          # Incident
          > Fill this in with the shift lead.
          Incident number: text
        """;

    [Fact]
    public void ReadsSectionsQuestionsConditionsAndRepeats()
    {
        var result = ChecklistParser.Parse(Inbound);

        Assert.Empty(result.Diagnostics);
        var definition = Assert.IsType<ChecklistDefinition>(result.Definition);
        Assert.Equal(["Arrival", "Unloading", "Incident"], definition.Sections.Select(s => s.Title));
        Assert.Equal("Check the truck before it is unloaded.", definition.Sections[0].Text);
        Assert.Equal(12, result.ItemCount);

        var temperature = definition.Find("load-space-temperature")!;
        Assert.Equal((ItemKind.Number, "°C", 2m, 8m), (temperature.Kind, temperature.Unit, temperature.Min, temperature.Max));
        Assert.Equal("Out of range: call the shift lead before unloading.", temperature.Hint);
        Assert.Equal(4, temperature.Line);

        var seal = definition.Find("seal-intact")!;
        Assert.Equal((ItemKind.YesNo, "yes"), (seal.Kind, seal.Expect.Single()));
        Assert.Equal(["seal-number", "photo-taken-by-the-shift-lead"], seal.Children.Select(c => c.Key));
        Assert.Equal(["no"], seal.Children[0].When!.Values);
        Assert.Null(seal.Children[0].When!.Of);
        Assert.Equal(ItemKind.Check, seal.Children[1].Kind);
        Assert.Equal(ItemKind.Check, definition.Find("delivery-note-checked")!.Kind);

        var pallet = definition.Find("pallet")!;
        Assert.Equal(ItemKind.Repeat, pallet.Kind);
        Assert.Equal(new Repeat(RepeatSource.Count, "pallets-received", "pallet"), pallet.Repeat);
        Assert.Equal(["pallet-label", "condition"], pallet.Children.Select(c => c.Key));
        Assert.All(pallet.Children, c => Assert.Null(c.When));
        var condition = definition.Find("condition")!;
        Assert.Equal(["ok", "damaged", "rejected"], condition.Options);
        Assert.Equal(["damaged", "rejected"], condition.Children[0].When!.Values);
        Assert.Equal(ItemKind.ManyOf, condition.Children[0].Kind);
        Assert.Equal(["pallet"], definition.Scopes()["what-is-damaged"]);

        Assert.True(definition.Find("bbd")!.Optional);

        var incident = definition.Sections[2];
        Assert.Equal(("seal-intact", false, false), (incident.When!.Of, incident.When.Not, incident.When.Deviation));
        Assert.Equal(["no"], incident.When.Values);
        Assert.Equal("Fill this in with the shift lead.", incident.Text);
    }

    [Fact]
    public void AnIfElsewhereLooksAtAnotherQuestionAndMakesAGroup()
    {
        var definition = ChecklistParser.Parse("""
            Delivery type: frozen / chilled / dry
            Seal intact: yes / no
            If Delivery type is frozen or chilled:
              Temperature: number °C
              If Temperature is 0..:
                Defrosted goods: yes / no
            If seal-intact is not yes:
              Shift lead informed
            """).Definition!;

        var cold = definition.Sections[0].Items[2];
        Assert.Equal(ItemKind.Group, cold.Kind);
        Assert.False(cold.Answered);
        Assert.Equal(("delivery-type", false), (cold.When!.Of, cold.When.Not));
        Assert.Equal(["frozen", "chilled"], cold.When.Values);
        Assert.Equal(["temperature", cold.Children[1].Key], cold.Children.Select(c => c.Key));
        var warm = cold.Children[1];
        Assert.Equal((ItemKind.Group, "temperature", 0m, (decimal?)null), (warm.Kind, warm.When!.Of, warm.When.Min, warm.When.Max));

        var seal = definition.Sections[0].Items[3];
        Assert.Equal(("seal-intact", true), (seal.When!.Of, seal.When.Not));
    }

    [Fact]
    public void ForEachFollowsACountAChoiceOrRowsTheWorkerAdds()
    {
        var definition = ChecklistParser.Parse("""
            Pallets: count
            Documents: many of CMR / delivery note / invoice
            For each document:
              Number: text
            For each pallet in Pallets:
              Label: text
              For each damage, as many as needed:
                What: text
            For each seal:
              Seal number: text
            """).Definition!;

        Assert.Equal(new Repeat(RepeatSource.Choices, "documents", "document"), definition.Find("document")!.Repeat);
        Assert.Equal(new Repeat(RepeatSource.Count, "pallets", "pallet"), definition.Find("pallet")!.Repeat);
        Assert.Equal(new Repeat(RepeatSource.Rows, null, "damage"), definition.Find("damage")!.Repeat);
        Assert.Equal(new Repeat(RepeatSource.Rows, null, "seal"), definition.Find("seal")!.Repeat);
        Assert.Equal(["pallet", "damage"], definition.Scopes()["what"]);
        Assert.True(definition.Find("seal")!.Answered);
        Assert.False(definition.Find("pallet")!.Answered);
    }

    [Fact]
    public void TheDefinitionSurvivesItsJsonAndOldJsonStillReads()
    {
        var definition = ChecklistParser.Parse(Inbound).Definition!;
        var json = definition.ToJson();

        Assert.Equal(json, ChecklistDefinition.FromJson(json).ToJson());
        Assert.Contains("\"kind\":\"Repeat\"", json, StringComparison.Ordinal);
        Assert.Contains("\"source\":\"Count\"", json, StringComparison.Ordinal);

        // a definition published before groups and repeats: no repeat, no when on a section, a condition without of
        var old = ChecklistDefinition.FromJson("""
            {"sections":[{"title":"A","items":[{"key":"seal","label":"Seal","kind":"YesNo","options":[],"expect":["yes"],
            "optional":false,"children":[{"key":"nr","label":"Nr","kind":"Text","options":[],"expect":[],"optional":false,
            "when":{"values":["no"],"deviation":false},"children":[],"line":2}],"line":1}]}]}
            """);
        Assert.Null(old.Sections[0].When);
        Assert.Null(old.Find("seal")!.Repeat);
        var when = old.Find("nr")!.When!;
        Assert.Equal(["no"], when.Values);
        Assert.Equal((false, null, false, false), (when.Deviation, when.Of, when.Not, when.Ranged));
    }

    [Theory]
    [InlineData("Ladungssicherung geprüft", "ladungssicherung-geprueft")]
    [InlineData("Größe & Maße (cm)", "groesse-masse-cm")]
    [InlineData("Café crème", "cafe-creme")]
    [InlineData("  --  ", "")]
    public void KeysComeFromLabels(string label, string key) => Assert.Equal(key, ChecklistParser.KeyOf(label));

    [Theory]
    [InlineData("Damage: photo", null, null, false, "Damage: photo")]
    [InlineData("Damage: photos 2..5", 2, 5, false, "Damage: photo 2..5")]
    [InlineData("Damage: photo ..3, optional", null, 3, true, "Damage: photo ..3, optional")]
    public void APhotoQuestionTakesHowManyPhotosItSays(string source, int? min, int? max, bool optional, string printed)
    {
        var definition = ChecklistParser.Parse(source).Definition!;
        var item = definition.Find("damage")!;

        Assert.Equal((ItemKind.Photo, (decimal?)min, (decimal?)max, optional), (item.Kind, item.Min, item.Max, item.Optional));
        Assert.Contains(printed, ChecklistPrinter.Print(definition), StringComparison.Ordinal);
        Assert.False(ChecklistAnswers.Fits(item, "1"));
    }

    [Fact]
    public void APhotoQuestionCompletesWithItsPhotosAndTakesNoMoreThanItsMost()
    {
        var definition = ChecklistParser.Parse("""
            Condition: ok / damaged, expect ok
              If damaged:
                Photo of the damage: photo 2..3
            Extra photos: photo, optional
            """).Definition!;
        (string, string, bool)[] damaged = [("condition", "damaged", true)];
        const string Damage = "photo-of-the-damage";

        Assert.True(ChecklistAnswers.IsComplete(definition, [("condition", "ok", false)]));
        Assert.False(ChecklistAnswers.IsComplete(definition, damaged, [Damage]));
        Assert.True(ChecklistAnswers.IsComplete(definition, damaged, [Damage, Damage]));
        Assert.True(ChecklistAnswers.TakesPhoto(definition, Damage, [Damage, Damage]));
        Assert.False(ChecklistAnswers.TakesPhoto(definition, Damage, [Damage, Damage, Damage]));
        Assert.False(ChecklistAnswers.TakesPhoto(definition, "condition", []));
        Assert.True(ChecklistAnswers.TakesPhoto(definition, "extra-photos", []));
    }

    [Theory]
    [InlineData("SSCC: scan", new string[0], "scan")]
    [InlineData("SSCC: scan QR code / EAN-13", new[] { "qr_code", "ean_13" }, "scan QR code / EAN-13")]
    [InlineData("SSCC: Scan qr / QRCode / code_128, optional", new[] { "qr_code", "code_128" }, "scan QR code / Code 128")]
    [InlineData("SSCC: scan Data Matrix/pdf 417/UPC A", new[] { "data_matrix", "pdf417", "upc_a" }, "scan Data Matrix / PDF417 / UPC-A")]
    public void AScanIsACodeTypedOrScannedNarrowedToFormats(string source, string[] formats, string printed)
    {
        var item = ChecklistParser.Parse(source).Definition!.Find("sscc")!;

        Assert.Equal(ItemKind.Scan, item.Kind);
        Assert.Equal(formats, item.Options);
        Assert.Contains("SSCC: " + printed, ChecklistPrinter.Print(ChecklistParser.Parse(source).Definition!), StringComparison.Ordinal);
        Assert.True(ChecklistAnswers.Fits(item, "340123450000000017"));
        Assert.False(ChecklistAnswers.Fits(item, "  "));
        Assert.False(ChecklistAnswers.Deviates(item, "anything"));
    }

    [Fact]
    public void AUniqueQuestionInAForEachIsReadAndPrintedBack()
    {
        var definition = ChecklistParser.Parse("For each pallet:\n  SSCC: scan, unique, optional\n  Weight: number kg").Definition!;

        Assert.True(definition.Find("sscc")!.Unique);
        Assert.False(definition.Find("weight")!.Unique);
        Assert.Contains("  SSCC: scan, unique, optional\n", ChecklistPrinter.Print(definition), StringComparison.Ordinal);
        // written only where it is set: the JSON of every other checklist stays as it was
        Assert.Contains("\"unique\":true", definition.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"unique\":false", definition.ToJson(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Label: scan, split GS1 into SSCC (00) / Batch (10)", true, "Label: scan, split GS1 into SSCC (00) / Batch (10)\n")]
    [InlineData("Label: scan, split GS1 into SSCC (00) / Batch (10), optional", true, "Label: scan, split GS1 into SSCC (00) / Batch (10)\n")]
    [InlineData("Label: scan, split GS1 into SSCC (00) / Batch (10), required", false, "Label: scan, split GS1 into SSCC (00) / Batch (10), required\n")]
    [InlineData("Label: scan, required", false, "Label: scan\n")]
    public void AScanThatFillsOtherQuestionsIsAHelperUnlessItSaysRequired(string line, bool optional, string printed)
    {
        var definition = ChecklistParser.Parse(line + "\nSSCC: text\nBatch: text").Definition!;

        Assert.Equal(optional, definition.Find("label")!.Optional);
        Assert.False(definition.Find("sscc")!.Optional);
        Assert.StartsWith(printed, ChecklistPrinter.Print(definition), StringComparison.Ordinal);
        Assert.Equal(WithoutLines(definition), WithoutLines(ChecklistParser.Parse(ChecklistPrinter.Print(definition)).Definition!));
    }

    [Fact]
    public void AScanSplitsItsCodeIntoOtherQuestionsInItsOwnInstance()
    {
        var definition = ChecklistParser.Parse("""
            For each pallet, as many as needed:
              Pallet label: scan QR code, split by ";" into SSCC / - / Best before / ...
              SSCC: text
              Best before: date
            Delivery: scan, split by comma into Note number / Pallets
            Note number: text
            Pallets: count
            """).Definition!;

        var label = definition.Find("pallet-label")!.Split!;
        Assert.Equal((SplitFormat.Separated, ";", true), (label.Format, label.Separator, label.Rest));
        Assert.Equal([new SplitPart("sscc"), new SplitPart(null), new SplitPart("best-before")], label.Into);
        Assert.Equal(",", definition.Find("delivery")!.Split!.Separator);
        var printed = ChecklistPrinter.Print(definition);
        Assert.Contains("Pallet label: scan QR code, split by \";\" into SSCC / - / Best before / ...", printed, StringComparison.Ordinal);
        Assert.Contains("Delivery: scan, split by comma into Note number / Pallets", printed, StringComparison.Ordinal);
        Assert.Equal(WithoutLines(definition), WithoutLines(ChecklistParser.Parse(printed).Definition!));
        Assert.Null(ChecklistParser.Parse("Label: scan").Definition!.Find("label")!.Split);
    }

    [Theory]
    [InlineData("split GS1 into SSCC (00) / Batch (10) / Best before (15) / Weight (3102)", SplitFormat.Gs1, "00 10 15 310n",
        "split GS1 into SSCC (00) / Batch (10) / Best before (15) / Weight (310n)")]
    [InlineData("split gs1 into Batch (10) / Count (37)", SplitFormat.Gs1, "10 37", "split GS1 into Batch (10) / Count (37)")]
    [InlineData("split data identifiers into Batch (1t) / Count (Q) / Best before (14D)", SplitFormat.DataIdentifiers, "1T Q 14D",
        "split DI into Batch (1T) / Count (Q) / Best before (14D)")]
    [InlineData("split by \";\" and \"=\" into SSCC (NVE) / Batch (CH)", SplitFormat.Pairs, "NVE CH", "split by \";\" and \"=\" into SSCC (NVE) / Batch (CH)")]
    [InlineData("split by pipe and colon into SSCC (nve) / Batch (charge)", SplitFormat.Pairs, "nve charge", "split by pipe and colon into SSCC (nve) / Batch (charge)")]
    [InlineData("split by newline and \":\" into SSCC (NVE) / Batch (CH)", SplitFormat.Pairs, "NVE CH", "split by newline and colon into SSCC (NVE) / Batch (CH)")]
    [InlineData("split JSON into SSCC (sscc) / Batch (lot.number)", SplitFormat.Json, "sscc lot.number", "split JSON into SSCC (sscc) / Batch (lot.number)")]
    [InlineData("split URL into Batch (lot) / Best before (exp)", SplitFormat.Url, "lot exp", "split URL into Batch (lot) / Best before (exp)")]
    [InlineData("split by positions into SSCC (1-18) / Batch (19-) ", SplitFormat.Positions, "1-18 19-", "split by positions into SSCC (1-18) / Batch (19-)")]
    public void AScanReadsTheUsualFormatsOfLabels(string split, SplitFormat format, string tags, string printed)
    {
        var source = $"Label: scan, {split}\nSSCC: text\nBatch: text\nBest before: date\nWeight: number kg\nCount: count";
        var result = ChecklistParser.Parse(source);
        Assert.Empty(result.Diagnostics);
        var read = result.Definition!.Find("label")!.Split!;

        Assert.Equal(format, read.Format);
        Assert.Equal(tags, string.Join(' ', read.Into.Select(p => p.Tag)));
        Assert.Contains("Label: scan, " + printed + "\n", ChecklistPrinter.Print(result.Definition), StringComparison.Ordinal);
        Assert.Equal(WithoutLines(result.Definition), WithoutLines(ChecklistParser.Parse(ChecklistPrinter.Print(result.Definition)).Definition!));
    }

    [Fact]
    public void TheGs1TableKnowsEveryAiOnceAndMeasuresByFamily()
    {
        Assert.Equal(Gs1.All.Count, Gs1.All.Select(a => a.Ai).Distinct().Count());
        Assert.Equal("310n", Gs1.Find("3103")!.Ai);
        Assert.Equal(Gs1Kind.Date, Gs1.Find("17")!.Kind);
        Assert.Null(Gs1.Find("19"));
        // GS1's AIs are prefix-free: reading raw data depends on it
        Assert.DoesNotContain(Gs1.All, a => Gs1.All.Any(b => b != a && b.Ai.TrimEnd('n').StartsWith(a.Ai.TrimEnd('n'), StringComparison.Ordinal) && (a.Ai.EndsWith('n') ? a.Ai.Length : a.Ai.Length) <= b.Ai.TrimEnd('n').Length && !a.Ai.EndsWith('n')));
    }

    // the definition's JSON without line numbers: two texts that read the same, written on other lines
    internal static string WithoutLines(ChecklistDefinition definition) =>
        System.Text.RegularExpressions.Regex.Replace(definition.ToJson(), "\"line\":\\d+,?", "");

    [Theory]
    [InlineData("Plate: text\nPlate: text", 2, "Two questions have the key \"plate\"")]
    [InlineData("# Arrival\nTemperature: number 8..2", 2, "The range starts above its end")]
    [InlineData("Temperature: numbr", 1, "\"numbr\" is no kind of answer")]
    [InlineData("Condition: one of ok", 1, "at least two options")]
    [InlineData("Condition: ok / OK", 1, "is there twice")]
    [InlineData("Seal intact: yes / no\n  If maybe:\n    Seal number: text", 2, "answered yes or no")]
    [InlineData("Seal intact: yes / no\n  If deviation:\n    Seal number: text", 2, "expects no answer")]
    [InlineData("Seal intact: yes / no\n  Seal number: text", 2, "A line indented below a question starts with If")]
    [InlineData("Seal intact: yes / no\n  If no:", 2, "If …: needs at least one question")]
    [InlineData("If no:\n  Seal number: text", 1, "say which question")]
    [InlineData("Seal number:", 1, "A line ending in a colon")]
    [InlineData("# Arrival", 1, "at least one question")]
    [InlineData("# Arrival\nPlate: text\n# Unloading", 3, "has no question")]
    [InlineData("Plate: text, #Plate", 1, "A key is lowercase")]
    [InlineData("Plate: text, yes / no", 1, "is not understood here")]
    [InlineData("Plate: text, optional, required", 1, "optional or required, not both")]
    [InlineData("# Arrival\n- Seal intact {yes/no}", 2, "without a dash in front")]
    [InlineData("Pallets: count pallets", 1, "A count has no unit")]
    [InlineData("Pallets: count 1..x", 1, "\"1..x\" is no range")]
    [InlineData("Pallets: count 0.5..2", 1, "whole numbers")]
    [InlineData("Plate: text, expect yes", 1, "Only a yes / no or a choice of one expects")]
    [InlineData("Condition: ok / bad, expect fine", 1, "\"fine\" is no option")]
    [InlineData(": text", 1, "needs a text")]
    [InlineData("> a note", 1, "goes right below a heading")]
    [InlineData("\tPlate", 1, "spaces, not tabs")]
    [InlineData("If Seal is no:\n  Why: text", 1, "No question above reads \"Seal\"")]
    [InlineData("If Plate is no:\n  Why: text\nPlate: yes / no", 1, "No question above reads \"Plate\"")]
    [InlineData("Plate: text\nIf Plate is x:\n  Why: text", 2, "can look at a yes / no, a choice, a number or a count")]
    [InlineData("Pallets: count\nIf Pallets is many:\n  Why: text", 2, "is a number")]
    [InlineData("Condition: ok / bad\nIf Condition is fine:\n  Why: text", 2, "\"fine\" is no option of \"Condition\"")]
    [InlineData("A: text\nC: yes / no, #seal\nIf seal is no:\n  D: text", 0, "")]
    [InlineData("A: yes / no\nB: yes / no, #a\nIf a is no:\n  D: text", 2, "Two questions have the key \"a\"")]
    [InlineData("For each pallet:\n  Label: text\nIf Label is x:\n  Why: text", 3, "is asked for each pallet")]
    [InlineData("For each pallet:", 1, "For each …: needs at least one question")]
    [InlineData("Plate: text\nFor each pallet in Plate:\n  Label: text", 2, "must be a count or a choice")]
    [InlineData("Seal: yes / no\n  For each pallet:\n    Label: text", 2, "not right below a question")]
    [InlineData("For each a:\n  For each b:\n    For each c:\n      For each d:\n        E: text", 4, "at most 3 deep")]
    [InlineData("For each pallet:\n  Pallet: text", 2, "Two questions have the key \"pallet\"")]
    [InlineData("  # Arrival\nPlate: text", 1, "A heading starts at the beginning of the line")]
    [InlineData("For each ?:\n  A: text", 1, "Say what is repeated")]
    [InlineData("Photo: photo 0..3", 1, "takes 1 to 20 photos")]
    [InlineData("Photo: photo 2..30", 1, "takes 1 to 20 photos")]
    [InlineData("Photo: photo 1.5..3", 1, "takes 1 to 20 photos")]
    [InlineData("Photo: photo jpg", 1, "is not understood after photo")]
    [InlineData("Photo: photo\n  If deviation:\n    Why: text", 2, "expects no answer")]
    [InlineData("SSCC: scan barcode", 1, "\"barcode\" is no barcode format")]
    [InlineData("SSCC: scan\n  If deviation:\n    Why: text", 2, "expects no answer")]
    [InlineData("SSCC: scan\nIf SSCC is x:\n  Why: text", 2, "can look at a yes / no, a choice, a number or a count")]
    [InlineData("Label: text, split by \";\" into A / B\nA: text\nB: text", 1, "Only a scan splits")]
    [InlineData("SSCC: scan, unique", 1, "is asked once, so it is unique anyway")]
    [InlineData("For each pallet:\n  Intact: yes / no, unique", 2, "Only a text, a scan, a number, a count or a date is unique")]
    [InlineData("Label: scan, split into A / B\nA: text\nB: text", 1, "Say how the code holds its values")]
    [InlineData("Label: scan, split by \";\" into A\nA: text", 1, "Name the questions it fills")]
    [InlineData("Label: scan, split by \";\" into - / -", 1, "Name the questions it fills")]
    [InlineData("Label: scan, split by slash into A / B\nA: text\nB: text", 1, "\"slash\" is no separator")]
    [InlineData("Label: scan, split by \";\" and \";\" into A (x) / B (y)\nA: text\nB: text", 1, "joined by something else")]
    [InlineData("Label: scan, split GS1 into A / B (10)\nA: text\nB: text", 1, "Say where \"A\"'s value is")]
    [InlineData("Label: scan, split GS1 into A (19) / B (10)\nA: text\nB: text", 1, "\"19\" is no GS1 application identifier")]
    [InlineData("Label: scan, split GS1 into A (17) / B (10)\nA: count\nB: text", 1, "GS1 (17) holds a date")]
    [InlineData("Label: scan, split GS1 into A (10) / B (15)\nA: date\nB: date", 1, "GS1 (10) holds no date")]
    [InlineData("Label: scan, split GS1 into A (00) / - / B (10)\nA: text\nB: text", 1, "Leave a value out by not naming it")]
    [InlineData("Label: scan, split DI into A (TT) / B (1T)\nA: text\nB: text", 1, "\"TT\" is no data identifier")]
    [InlineData("Label: scan, split by positions into A (5-2) / B (6-)\nA: text\nB: text", 1, "\"5-2\" are no positions")]
    [InlineData("Label: scan, split JSON into A (lot number) / B (x)\nA: text\nB: text", 1, "without spaces")]
    [InlineData("Label: scan, split by \";\" into A / Batch\nA: text", 1, "No question reads \"Batch\"")]
    [InlineData("Label: scan, split by \";\" into A / A\nA: text", 1, "filled twice")]
    [InlineData("Label: scan, split by \";\" into A / Label\nA: text", 1, "filled twice by this split, or by itself")]
    [InlineData("Label: scan, split by \";\" into A / B\nA: text\nB: photo", 1, "can't be filled from a code")]
    [InlineData("Label: scan, split by \";\" into A / B\nA: text\nFor each pallet:\n  B: text", 1, "not asked in the same For each")]
    public void NamesMistakesAtTheirLines(string source, int line, string message)
    {
        var result = ChecklistParser.Parse(source);

        if (line == 0)
        {
            Assert.Empty(result.Diagnostics);
            return;
        }
        Assert.Null(result.Definition);
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Message.Contains(message, StringComparison.Ordinal));
        Assert.Equal(line, diagnostic.Line);
    }

    [Fact]
    public void ACorrectTextHasNoMistakeEvenWithCommentsAndOpenRanges()
    {
        var result = ChecklistParser.Parse("""
            <!-- written by the inbound team -->
            // and checked by the office
            Pallets: count 1..
            Weight: number kg ..1200
            Temperature: number °C -25.5..-18
            Covered
            Gate: one of A / B, expect A or B
            Damage: many of wrapping / goods, optional
            """);

        Assert.Empty(result.Diagnostics);
        var definition = result.Definition!;
        Assert.Equal((1m, (decimal?)null), (definition.Find("pallets")!.Min, definition.Find("pallets")!.Max));
        Assert.Equal(1200m, definition.Find("weight")!.Max);
        Assert.Equal(-25.5m, definition.Find("temperature")!.Min);
        Assert.Equal(ItemKind.Check, definition.Find("covered")!.Kind);
        Assert.Equal(["A", "B"], definition.Find("gate")!.Expect);
        Assert.True(definition.Find("damage")!.Optional);
        Assert.Equal("", definition.Sections[0].Title);
    }

    [Fact]
    public void PrintsWhatItReadsSoTheTextComesBackTheSame()
    {
        var definition = ChecklistParser.Parse(Inbound).Definition!;

        var printed = ChecklistPrinter.Print(definition);

        Assert.Equal(WithoutLines(definition), WithoutLines(ChecklistParser.Parse(printed).Definition!));
        Assert.Equal(Inbound + "\n", printed);
        // an option holding " or " keeps the slash, so that it reads back the same
        var odd = ChecklistParser.Parse("Answer: this or that / other / none, expect this or that / none\n  If this or that / other:\n    Why: text\n").Definition!;
        Assert.Equal(["this or that", "none"], odd.Find("answer")!.Expect);
        Assert.Contains("If this or that / other:", ChecklistPrinter.Print(odd), StringComparison.Ordinal);
        Assert.Equal(WithoutLines(odd), WithoutLines(ChecklistParser.Parse(ChecklistPrinter.Print(odd)).Definition!));
    }
}
