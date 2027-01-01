using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Workbook.Hosting.Pdf;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>A checklist about an asset (W-50): its line in the text, and a run that keeps what was known when it started.</summary>
public sealed class RunOnAssetTests
{
    [Theory]
    [InlineData("Asset is Trailer")]
    [InlineData("Asset is Trailer, show Mileage / Next inspection / km/h limit")]
    [InlineData("Reference is like \"LS-9999\"\nAsset is Rental trailer")]
    [InlineData("Asset is Trailer, show Status\n\nDamage on the trailer: damages\n  > Walk around it once.")]
    [InlineData("Asset is Trailer, show Status\n\nMileage read: number km, updates Mileage\nState: free / rented, updates Status, optional")]
    public void TheAssetsLineIsReadAndPrintedBack(string source)
    {
        // the first question comes after an empty line
        source += source.Contains("\n\n", StringComparison.Ordinal) ? "\nPlate: text" : "\n\nPlate: text";
        var parsed = ChecklistParser.Parse(source);

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(source + "\n", ChecklistPrinter.Print(parsed.Definition!));
    }

    [Fact]
    public void TheLineSaysWhichTypeAndWhatToShow()
    {
        var asset = ChecklistParser.Parse("asset is Trailer , show Mileage / km/h limit\nPlate: text").Definition!.Asset!;

        Assert.Equal("Trailer", asset.Type);
        Assert.Equal(["Mileage", "km/h limit"], asset.Show);
        // with a colon it stays a question
        var question = ChecklistParser.Parse("Asset is clean: yes / no").Definition!;
        Assert.Null(question.Asset);
        Assert.Equal("Asset is clean", question.Sections[0].Items[0].Label);
    }

    [Theory]
    [InlineData("Asset is Trailer\nAsset is Forklift\nPlate: text", 2, "named once already, on line 1")]
    [InlineData("Plate: text\n  Asset is Trailer", 2, "not indented")]
    [InlineData("Asset is Trailer, Mileage\nPlate: text", 1, "after show the fields")]
    [InlineData("Asset is Trailer, show Mileage, Remarks\nPlate: text", 1, "after show the fields")]
    [InlineData("Asset is Trailer, show Mileage / mileage\nPlate: text", 1, "there twice")]
    public void AMistakeInTheAssetsLineSaysWhatToWrite(string source, int line, string message)
    {
        var mistake = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(line, mistake.Line);
        Assert.Contains(message, mistake.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Mileage: number, updates Mileage", 1, "Asset is Trailer")]
    [InlineData("Asset is Trailer\nMileage: number, updates", 2, "which field")]
    [InlineData("Asset is Trailer\nMileage: number, updates Mileage, updates Remarks", 2, "one per question")]
    [InlineData("Asset is Trailer\nClean: check, updates Remarks", 2, "update no field")]
    [InlineData("Asset is Trailer\nDamage: photo, updates Remarks", 2, "update no field")]
    [InlineData("Asset is Trailer\nMileage: number, updates Mileage\nMileage again: number, updates mileage", 3, "on line 2")]
    [InlineData("Asset is Trailer\nWheels: count\nFor each wheel:\n  Tread: number, updates Tread", 4, "once for each wheel")]
    public void AMistakeInAnUpdateSaysWhatToWrite(string source, int line, string message)
    {
        var mistake = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(line, mistake.Line);
        Assert.Contains(message, mistake.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Damage: damages", 1, "Asset is Trailer")]
    [InlineData("Asset is Trailer\nDamage: damages\nOther damage: damages", 3, "already, on line 2")]
    [InlineData("Asset is Trailer\nDamage: damages, optional", 2, "takes nothing more")]
    [InlineData("Asset is Trailer\nDamage: damages 1..3", 2, "takes nothing more")]
    [InlineData("Asset is Trailer\nDamage: damages, updates Remarks", 2, "takes nothing more")]
    [InlineData("Asset is Trailer\nWheels: count\nFor each wheel:\n  Damage: damages", 4, "not in a For each")]
    public void AMistakeInTheDamagesLineSaysWhatToWrite(string source, int line, string message)
    {
        var mistake = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(line, mistake.Line);
        Assert.Contains(message, mistake.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingLooksAtTheDamagesAsTheyHaveNoAnswer()
    {
        Assert.NotEmpty(ChecklistParser.Parse("Asset is Trailer\nDamage: damages\n  If yes:\n    What: text").Diagnostics);
        Assert.NotEmpty(ChecklistParser.Parse("Asset is Trailer\nDamage: damages\nIf Damage is yes:\n  What: text").Diagnostics);
        Assert.NotEmpty(ChecklistParser.Parse("Asset is Trailer\nDamage: damages\nSummary:\n  Count: count of Damage").Diagnostics);
    }

    // every kind of answer, one that doesn't show, one that isn't given, and a field no longer used
    [Fact]
    public void WhatTheAnswersSayAboutTheAsset()
    {
        static AssetField Field(string label, FieldKind kind, bool retired = false, params string[] choices) =>
            new(FieldKey.Create(ChecklistParser.KeyOf(label)).GetValueOrThrow(), FieldLabel.Create(label).GetValueOrThrow(), kind, Tarol.Options.Option.None, false,
                Tarol.Options.Option.None, Tarol.Options.Option.None, [.. choices.Select(c => ChoiceText.Create(c).GetValueOrThrow())],
                Tarol.Options.Option.None, Tarol.Options.Option.None, retired);
        AssetField[] fields =
        [
            Field("Mileage", FieldKind.WholeNumber), Field("Tread", FieldKind.DecimalNumber), Field("Lift", FieldKind.YesNo), Field("Inspection", FieldKind.CalendarDate),
            Field("Status", FieldKind.Choice, false, "Free", "Rented"), Field("Remarks", FieldKind.FreeText), Field("Plate", FieldKind.FreeText), Field("Old", FieldKind.FreeText, true),
        ];
        var definition = ChecklistParser.Parse("""
            Asset is Trailer
            Km: count, updates Mileage
            Profile: number mm, updates Tread
            Lift works: yes / no, updates Lift
              If no:
                Why not: text, updates Remarks
            Next one: date, updates Inspection
            State: free / lost, updates Status
            Plate read: scan, updates Plate, optional
            Old one: text, updates Old
            """).Definition!;
        definition = definition with { Asset = definition.Asset!.With(fields, [], definition.AllItems()) };
        // as the run stores it
        definition = ChecklistDefinition.FromJson(definition.ToJson());
        Dictionary<string, string> answers = new()
        {
            ["km"] = "88900", ["profile"] = "7.5", ["lift-works"] = "yes", ["why-not"] = "stuck", ["next-one"] = "2027-05-31", ["state"] = "free", ["old-one"] = "x",
        };

        string[] Found() => [.. definition.Asset!.Changed(AssetUse.FoundOut(definition, answers)).Select(c => $"{c.Label}: {c.Shown}")];

        // the choice as the field writes it
        Assert.Equal(["Mileage: 88,900", "Tread: 7.5", "Lift: Yes", "Inspection: 2027-05-31", "Status: Free"], Found());
        answers["lift-works"] = "no";
        answers["state"] = "lost";
        Assert.Equal(["Mileage: 88,900", "Tread: 7.5", "Lift: No", "Remarks: stuck", "Inspection: 2027-05-31", "Status: lost"], Found());
    }

    private sealed record Place(WebApplicationFactory<Program> Host, HttpClient Client, string Type, string Asset) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Host.DisposeAsync();
        }

        public Task Known(params JsonObject[] values) =>
            Client.Change($"/api/assets/{Asset}/save-asset-values", new JsonObject { ["type"] = Type, ["values"] = new JsonArray([.. values]), ["reason"] = null });

        public JsonObject Start(string checklist, bool test = false, string? asset = null, string? type = null) => new()
        {
            ["checklist"] = checklist, ["asset"] = asset ?? Asset, ["assetType"] = type ?? Type, ["reference"] = "R-1", ["performedBy"] = "Kim", ["test"] = test,
        };

        // a version in test, which a test run can be started on
        public async Task<string> InTest(string text)
        {
            var checklist = await Client.Change("/api/checklists", new JsonObject { ["title"] = "Handover " + Guid.NewGuid(), ["customer"] = null, ["description"] = null });
            await Client.Change($"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = text });
            await Client.Change($"/api/checklists/{checklist}/release-for-testing", []);
            return checklist;
        }

        public async Task<JsonNode> Run(string run)
        {
            using var response = await Client.GetAsync($"/api/runs/{run}", TestContext.Current.CancellationToken);
            return JsonNode.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
        }
    }

    private static async Task<Place> Trailer()
    {
        var host = WorkbookHost.Start();
        var client = host.As("admin,worker,it");
        await client.Change("/api/value-lists/save-value-lists", new JsonObject { ["source"] = "# Docks\n1\n2\n" });
        var type = await client.Change("/api/asset-types", new JsonObject { ["name"] = "Trailer" });
        foreach (var (key, label, kind, unit) in new[] { ("mileage", "Mileage", "WholeNumber", "km"), ("tail-lift", "Tail lift", "YesNo", null), ("remarks", "Remarks", "FreeText", null) })
        {
            await client.Change($"/api/asset-types/{type}/add-asset-field", new JsonObject
            {
                ["key"] = key, ["label"] = label, ["kind"] = kind, ["unit"] = unit, ["required"] = false, ["min"] = null, ["max"] = null, ["choices"] = new JsonArray(), ["pattern"] = null, ["meaning"] = null,
            });
        }
        var asset = await client.Change("/api/assets", new JsonObject { ["type"] = type, ["number"] = "HH-TR 101" });
        return new Place(host, client, type, asset);
    }

    private static JsonObject Value(string field, string? text = null, decimal? number = null, bool? flag = null) =>
        new() { ["field"] = field, ["text"] = text, ["number"] = number, ["date"] = null, ["flag"] = flag };

    private static string[] Known(JsonNode run) =>
        [.. ChecklistDefinition.FromJson((string)run["definition"]!).Asset!.Known!.Select(k => $"{k.Label}: {k.Shown}")];

    private static async Task Refused(Place place, string path, JsonObject body, string code)
    {
        using var response = await place.Client.Post(path, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.False(response.IsSuccessStatusCode, text);
        Assert.Contains(code, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunKeepsWhatWasKnownWhenItStarted()
    {
        await using var place = await Trailer();
        await place.Known(Value("mileage", number: 120_500), Value("tail-lift", flag: false), Value("remarks", text: "Scratch on the left side"));
        var checklist = await place.InTest("Asset is trailer\nClean: yes / no\n");

        var first = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true));
        await place.Known(Value("remarks", text: "Repaired"), Value("tail-lift"));
        var second = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true));

        var run = await place.Run(first);
        Assert.Equal("HH-TR 101", (string?)run["assetNumber"]);
        Assert.Equal(place.Asset, (string?)run["asset"]);
        Assert.True((bool?)run["test"]);
        Assert.Equal(["Mileage: 120,500 km", "Tail lift: No", "Remarks: Scratch on the left side"], Known(run));
        // the next one sees what changed; what is empty isn't shown unless the checklist names it
        Assert.Equal(["Mileage: 120,500 km", "Remarks: Repaired"], Known(await place.Run(second)));

        // and the asset finds its runs
        // (the list follows the events a moment later)
        var found = 0;
        for (var i = 0; i < 100 && found != 2; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            using var list = await place.Client.GetAsync($"/api/runs?asset={place.Asset}", TestContext.Current.CancellationToken);
            found = JsonNode.Parse(await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!["items"]!.AsArray().Count;
        }
        Assert.Equal(2, found);
    }

    [Fact]
    public async Task TheFieldsItNamesShowInItsOrderAlsoEmptyOnesAndOnesWordedAnew()
    {
        await using var place = await Trailer();
        await place.Known(Value("mileage", number: 10), Value("tail-lift", flag: true));
        var checklist = await place.InTest("Asset is Trailer, show Remarks / mileage\nClean: yes / no\n");
        // the field keeps its key, so the checklist still finds it
        await place.Client.Change($"/api/asset-types/{place.Type}/change-asset-field", new JsonObject
        {
            ["key"] = "mileage", ["label"] = "Odometer", ["unit"] = "km", ["required"] = false, ["min"] = null, ["max"] = null, ["choices"] = new JsonArray(), ["pattern"] = null, ["meaning"] = null,
        });

        var run = await place.Run(await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true)));

        Assert.Equal(["Remarks: not filled in", "Odometer: 10 km"], Known(run));
    }

    [Fact]
    public async Task ARunIsRefusedWithoutItsAssetWithAnotherOneAndForAFieldThereIsNot()
    {
        await using var place = await Trailer();
        var checklist = await place.InTest("Asset is Trailer\nClean: yes / no\n");
        var forklift = await place.Client.Change("/api/asset-types", new JsonObject { ["name"] = "Forklift" });
        var other = await place.Client.Change("/api/assets", new JsonObject { ["type"] = forklift, ["number"] = "FL 7" });

        await Refused(place, "/api/runs/test", new JsonObject { ["checklist"] = checklist, ["reference"] = "R-1", ["performedBy"] = "Kim" }, "AssetNeeded");
        await Refused(place, "/api/runs/on-asset", place.Start(checklist, test: true, asset: other, type: forklift), "AssetOfOtherType");
        // the asset with the type of another one
        await Refused(place, "/api/runs/on-asset", place.Start(checklist, test: true, asset: other), "AssetOfOtherType");
        // not released yet, so there is no real run
        await Refused(place, "/api/runs/on-asset", place.Start(checklist), "ChecklistNotPublished");
        await Refused(place, "/api/runs/on-asset", place.Start(await place.InTest("Plate: text\n"), test: true), "NoAssetAsked");
        await Refused(place, "/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer, show Colour\nPlate: text\n"), test: true), "AssetFieldMissing");

        await place.Client.Change($"/api/assets/{place.Asset}/retire-asset", []);
        await Refused(place, "/api/runs/on-asset", place.Start(checklist, test: true), "AssetNotInUse");
    }

    [Fact]
    public async Task AReleasedChecklistStartsARealRunOnlyWithTheAsset()
    {
        await using var place = await Trailer();
        var checklist = await Released(place, "Asset is Trailer\nClean: yes / no, optional\n");

        await Refused(place, "/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "R-1", ["performedBy"] = "Kim" }, "AssetNeeded");
        var run = await place.Run(await place.Client.Change("/api/runs/on-asset", place.Start(checklist)));
        Assert.False((bool?)run["test"]);
        Assert.Equal(1, (int?)run["checklistVersion"]);
    }

    // the released version, by the way a person goes: a test run, and somebody else releases it
    private static async Task<string> Released(Place place, string text, params (string Item, string Value)[] answers)
    {
        var checklist = await place.InTest(text);
        await place.Client.Change("/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 1 });
        var test = await Filled(place, checklist, true, answers);
        for (var i = 0; i < 100 && (await place.Client.Checklist(checklist))["testRuns"]!.AsArray().Count == 0; i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        using var released = await place.Client.PostAs("somebody-else", "admin", $"/api/checklists/{checklist}/release-version", new JsonObject { ["version"] = 1, ["seen"] = new JsonArray(test) });
        Assert.Equal(HttpStatusCode.NoContent, released.StatusCode);
        return checklist;
    }

    private static async Task<string> Filled(Place place, string checklist, bool test, params (string Item, string Value)[] answers)
    {
        var run = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test));
        foreach (var (item, value) in answers)
            await place.Client.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = item, ["value"] = value, ["note"] = null, ["reason"] = null });
        await place.Client.Change($"/api/runs/{run}/complete-run", []);
        return run;
    }

    private static async Task<JsonNode> AssetOf(Place place)
    {
        using var response = await place.Client.GetAsync($"/api/assets/{place.Asset}", TestContext.Current.CancellationToken);
        return JsonNode.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task ACompletedChecklistUpdatesItsAssetAndATestRunDoesNot()
    {
        await using var place = await Trailer();
        await place.Known(Value("mileage", number: 88_210), Value("remarks", text: "Scratch"));
        (string, string)[] answers = [("km", "88900"), ("lift", "no")];
        var checklist = await Released(place, "Asset is Trailer\nKm: number km, updates Mileage\nLift: yes / no, updates Tail lift\n", answers);
        // the test run is completed and counted, and changed nothing
        Assert.Equal(88_210, (decimal?)(await AssetOf(place))["values"]!.AsArray().Single(v => (string?)v!["field"] == "mileage")!["number"]);

        var run = await Filled(place, checklist, false, answers);

        var asset = await AssetOf(place);
        for (var i = 0; i < 100 && asset["values"]!.AsArray().Count < 3; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            asset = await AssetOf(place);
        }
        var values = asset["values"]!.AsArray().ToDictionary(v => (string)v!["field"]!, v => v!);
        Assert.Equal(88_900, (decimal?)values["mileage"]["number"]);
        Assert.False((bool?)values["tail-lift"]["flag"]);
        // what it doesn't name stays
        Assert.Equal("Scratch", (string?)values["remarks"]["text"]);
        var entry = asset["history"]!.AsArray().Last()!;
        Assert.Equal(run, (string?)entry["run"]);
        Assert.Equal("R-1", (string?)entry["reference"]);

        // an admin corrects it
        await place.Known(Value("mileage", number: 88_800));
        Assert.Equal(88_800, (decimal?)(await AssetOf(place))["values"]!.AsArray().Single(v => (string?)v!["field"] == "mileage")!["number"]);
        // the run still says what it changed
        Assert.Equal(2, (await place.Run(run))["assetValues"]!.AsArray().Count);
    }

    [Theory]
    [InlineData("Mileage: number km, at least Mileage")]
    [InlineData("Mileage: number km ..900000, at least Mileage")]
    [InlineData("Mileage: count, at least Mileage - 10, at most Mileage + 5000, updates Mileage")]
    [InlineData("Tread: number mm, at most Tyre tread + 0.5")]
    [InlineData("Next one: date, at least Next inspection + 30, optional")]
    [InlineData("Plate: text 4..12, same as known Licence plate")]
    [InlineData("State: free / rented, same as known Status")]
    public void AComparisonWithWhatIsKnownIsReadAndPrintedBack(string question)
    {
        var source = "Asset is Trailer\n\n" + question + "\n";
        var parsed = ChecklistParser.Parse(source);

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(source, ChecklistPrinter.Print(parsed.Definition!));
    }

    [Theory]
    [InlineData("Mileage: number, at least Mileage", 1, "Asset is Trailer")]
    [InlineData("Asset is Trailer\nMileage: number, at least", 2, "which field")]
    [InlineData("Asset is Trailer\nMileage: number, at least 5", 2, "are a range")]
    [InlineData("Asset is Trailer\nMileage: number, at least Mileage, at least Load", 2, "one field at each end")]
    [InlineData("Asset is Trailer\nMileage: number, at least Mileage, same as known Mileage", 2, "one field at each end")]
    [InlineData("Asset is Trailer\nMileage: number 5.., at least Mileage", 2, "same end twice")]
    [InlineData("Asset is Trailer\nNext: date ..today, at most Next", 2, "same end twice")]
    [InlineData("Asset is Trailer\nPlate: text, at least Plate", 2, "Only a number, a count or a date")]
    [InlineData("Asset is Trailer\nClean: check, same as known Clean", 2, "aren't compared")]
    [InlineData("Asset is Trailer\nNext: date, at least Next + 1.5", 2, "whole numbers")]
    [InlineData("Asset is Trailer\nLift: yes / no, expect yes, same as known Lift", 2, "already")]
    [InlineData("Asset is Trailer\nPlate: text, like \"AA-99\", same as known Plate", 2, "already")]
    [InlineData("Asset is Trailer\nReference is text, same as known Plate\nPlate: text", 2, "The reference takes")]
    public void AMistakeInAComparisonSaysWhatToWrite(string source, int line, string message)
    {
        var mistake = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(line, mistake.Line);
        Assert.Contains(message, mistake.Message, StringComparison.Ordinal);
    }

    // every kind, as the run has it: what deviates, and that a field that is empty or no longer used expects nothing
    [Fact]
    public void WhatIsKnownBecomesWhatIsExpected()
    {
        static AssetField Field(string label, FieldKind kind, bool retired = false) =>
            new(FieldKey.Create(ChecklistParser.KeyOf(label)).GetValueOrThrow(), FieldLabel.Create(label).GetValueOrThrow(), kind, Tarol.Options.Option.None, false,
                Tarol.Options.Option.None, Tarol.Options.Option.None, [], Tarol.Options.Option.None, Tarol.Options.Option.None, retired);
        AssetField[] fields =
        [
            Field("Km", FieldKind.WholeNumber), Field("Inspection", FieldKind.CalendarDate), Field("Lift", FieldKind.YesNo),
            Field("Status", FieldKind.Choice), Field("Plate", FieldKind.FreeText), Field("Empty", FieldKind.WholeNumber), Field("Old", FieldKind.WholeNumber, true),
        ];
        var none = new FieldValue(fields[0].Key, Tarol.Options.Option.None, Tarol.Options.Option.None, Tarol.Options.Option.None, Tarol.Options.Option.None);
        FieldValue[] values =
        [
            none with { Number = 100m }, none with { Field = fields[1].Key, Date = new DateOnly(2027, 5, 31) }, none with { Field = fields[2].Key, Flag = true },
            none with { Field = fields[3].Key, Text = "Free" }, none with { Field = fields[4].Key, Text = "KS-TR (1)" }, none with { Field = fields[6].Key, Number = 7m },
        ];
        var definition = KnownRules.Write(ChecklistParser.Parse("""
            Asset is Trailer
            Km read: number km, at least Km, at most Km + 50
              If deviation:
                Why: text
            Same km: count, same as known Km
            Next: date, at least Inspection + 1, at most Inspection + 30
            Lift works: yes / no, same as known Lift
            State: free / rented, same as known Status
            Plate read: text, same as known Plate
            New: number, at least Empty
            Gone: number, at least Old
            """).Definition!, fields, values);
        // as the run stores it
        definition = ChecklistDefinition.FromJson(definition.ToJson());
        bool Deviates(string item, string value) => ChecklistAnswers.Deviates(definition.Find(item)!, value);

        Assert.Equal([true, false, false, true], new[] { "99.9", "100", "150", "151" }.Select(v => Deviates("km-read", v)));
        Assert.Equal([true, false, true], new[] { "99", "100", "101" }.Select(v => Deviates("same-km", v)));
        Assert.Equal([true, false, false, true], new[] { "2027-05-31", "2027-06-01", "2027-06-30", "2027-07-01" }.Select(v => Deviates("next", v)));
        Assert.Equal([false, true], new[] { "yes", "no" }.Select(v => Deviates("lift-works", v)));
        Assert.Equal([false, true], new[] { "free", "rented" }.Select(v => Deviates("state", v)));
        // the text as it is, not as a pattern
        Assert.Equal([false, false, true], new[] { "KS-TR (1)", " ks-tr (1)", "KS-TR 1" }.Select(v => Deviates("plate-read", v)));
        Assert.Equal([false, false], new[] { "new", "gone" }.Select(i => Deviates(i, "0")));
        Assert.All(definition.AllItems(), i => Assert.Null(i.Compare));
    }

    // the owner's example: the mileage isn't less than it was; a lower one is a deviation with a note, and is taken over
    [Fact]
    public async Task AMileageBelowTheKnownOneNeedsANote()
    {
        await using var place = await Trailer();
        await place.Known(Value("mileage", number: 120_500));
        var checklist = await place.InTest("Asset is Trailer\nMileage read: number km, at least Mileage, updates Mileage\n");
        var run = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true));
        static JsonObject Read(string value) => new() { ["item"] = "mileage-read", ["value"] = value, ["note"] = null, ["reason"] = null };

        await Refused(place, $"/api/runs/{run}/answer-item", Read("120499"), "NoteRequired");
        await Answer(place, run, "mileage-read", "12050", "New odometer");
        Assert.Equal(1, (int)(await place.Run(run))["deviations"]!);

        var next = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true));
        await Answer(place, next, "mileage-read", "120500");
        Assert.Equal(0, (int)(await place.Run(next))["deviations"]!);
    }

    [Theory]
    [InlineData("Load: number, at least Load", "AssetFieldMissing")]
    [InlineData("Plate: text, same as known Mileage", "AssetFieldKind")]
    [InlineData("Day: date, at least Mileage", "AssetFieldKind")]
    public async Task AComparisonThatCannotBeMadeStartsNoRun(string question, string code)
    {
        await using var place = await Trailer();
        await Refused(place, "/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer\n" + question + "\n"), test: true), code);
    }

    // an answer that updates a field is expected to be what the field takes, unless the question says something itself
    [Fact]
    public async Task AnUpdateIsExpectedToFitItsField()
    {
        await using var place = await Trailer();
        async Task Change(string key, string label, decimal? min, decimal? max, string? pattern, string? meaning) =>
            await place.Client.Change($"/api/asset-types/{place.Type}/change-asset-field", new JsonObject
            {
                ["key"] = key, ["label"] = label, ["unit"] = null, ["required"] = false, ["min"] = min, ["max"] = max, ["choices"] = new JsonArray(),
                ["pattern"] = pattern, ["meaning"] = meaning,
            });
        await Change("mileage", "Mileage", 10, 2_000_000, null, null);
        await Change("remarks", "Remarks", null, null, "[A-Z]{2}-[0-9]{2}", "two letters and two digits");
        var run = await place.Client.Change("/api/runs/on-asset", place.Start(await place.InTest(
            "Asset is Trailer\nKm: number 5.., updates Mileage\nRemark: text, updates Remarks\n"), test: true));
        var definition = ChecklistDefinition.FromJson((string)(await place.Run(run))["definition"]!);

        Assert.Equal((5m, 2_000_000m), (definition.Find("km")!.Min, definition.Find("km")!.Max));
        await Refused(place, $"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "remark", ["value"] = "x", ["note"] = null, ["reason"] = null }, "NoteRequired");
        await Answer(place, run, "remark", "KS-12");
        Assert.Equal(0, (int)(await place.Run(run))["deviations"]!);
    }

    private static async Task Answer(Place place, string run, string item, string value, string? note = null) =>
        await place.Client.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = item, ["value"] = value, ["note"] = note, ["reason"] = null });

    private static async Task Photo(Place place, string run, string item, int of)
    {
        using (var photo = await place.Client.PostPhoto(run, "damage.jpg", TestContext.Current.CancellationToken, item))
            Assert.True(photo.IsSuccessStatusCode, await photo.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        // the run notes it a moment later
        for (var i = 0; i < 100 && (await place.Run(run))["photos"]!.AsArray().Count < of; i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonNode> Until(Place place, Func<JsonNode, bool> there)
    {
        var asset = await AssetOf(place);
        for (var i = 0; i < 100 && !there(asset); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            asset = await AssetOf(place);
        }
        Assert.True(there(asset), asset.ToJsonString());
        return asset;
    }

    private static string[] Questions(JsonNode run) =>
        [.. ChecklistDefinition.FromJson((string)run["definition"]!).AllItems().Where(i => i.Damage is not null).Select(i => i.Label)];

    // the owner's example: handed over without damage, back with one, known at the next handover, worse, repaired
    [Fact]
    public async Task ADamageFoundOnReturnIsKnownAtTheNextHandoverUntilItIsRepaired()
    {
        await using var place = await Trailer();
        var checklist = await Released(place, "Asset is Trailer\nDamage: damages\n", ("damage--new", "no"));
        Task<string> Start() => place.Client.Change("/api/runs/on-asset", place.Start(checklist));
        Task Complete(string run) => place.Client.Change($"/api/runs/{run}/complete-run", []);

        // back with a damage: where and what, and a photo, before it can be completed
        var back = await Start();
        Assert.Empty(Questions(await place.Run(back)));
        await Answer(place, back, "damage--new", "yes", "The driver hit a ramp");
        await Answer(place, back, "damage--count", "1");
        await Answer(place, back, "damage--each.1.damage--what", "Dent in the rear door");
        await Refused(place, $"/api/runs/{back}/complete-run", [], "Incomplete");
        await Photo(place, back, "damage--each.1.damage--photos", 1);
        await Complete(back);
        var asset = await Until(place, a => a["damages"]!.AsArray().Count == 1);
        var damage = asset["damages"]![0]!;
        Assert.Equal((1, "Dent in the rear door", back, false), ((int)damage["number"]!, (string)damage["what"]!, (string)damage["run"]!, (bool)damage["repaired"]!));
        var photo = Assert.Single(damage["photos"]!.AsArray());

        // the next worker sees it with its photo: as known is no deviation and changes nothing
        var next = await Start();
        var question = ChecklistDefinition.FromJson((string)(await place.Run(next))["definition"]!).Find("damage--1")!;
        Assert.Equal("Known damage 1: Dent in the rear door", question.Label);
        Assert.Equal([(string)photo!], question.Damage!.Photos.Select(p => p.ToString()));
        await Answer(place, next, "damage--1", "as known");
        await Answer(place, next, "damage--new", "no");
        await Complete(next);
        Assert.Equal(0, (int)(await place.Run(next))["deviations"]!);

        // worse says how, and the description tells both
        var worse = await Start();
        await Refused(place, $"/api/runs/{worse}/answer-item", new JsonObject { ["item"] = "damage--1", ["value"] = "worse", ["note"] = null, ["reason"] = null }, "NoteRequired");
        await Answer(place, worse, "damage--1", "worse", "The door\ndoesn't close");
        await Photo(place, worse, "damage--1--photos", 1);
        await Answer(place, worse, "damage--new", "no");
        await Complete(worse);
        asset = await Until(place, a => a["damages"]![0]!["photos"]!.AsArray().Count == 2);
        Assert.Equal("Dent in the rear door; worse: The door doesn't close", (string?)asset["damages"]![0]!["what"]);
        // as known left no trace
        Assert.Equal(["Added", "DamageFound", "DamageWorse"], asset["history"]!.AsArray().Select(h => (string?)h!["action"]));

        // repaired: kept on the asset, no longer asked
        var repaired = await Start();
        await Answer(place, repaired, "damage--1", "repaired");
        await Answer(place, repaired, "damage--new", "no");
        await Complete(repaired);
        asset = await Until(place, a => (bool)a["damages"]![0]!["repaired"]!);
        Assert.Equal(0, (int)asset["openDamages"]!);
        Assert.Empty(Questions(await place.Run(await Start())));
    }

    [Fact]
    public async Task ATestRunNotesNoDamage()
    {
        await using var place = await Trailer();
        var run = await place.Client.Change("/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer\nDamage: damages\n"), test: true));
        await Answer(place, run, "damage--new", "yes", "A try");
        await Answer(place, run, "damage--count", "1");
        await Answer(place, run, "damage--each.1.damage--what", "Dent");
        await Photo(place, run, "damage--each.1.damage--photos", 1);
        await place.Client.Change($"/api/runs/{run}/complete-run", []);
        // what would reach the asset does so a moment later
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Empty((await AssetOf(place))["damages"]!.AsArray());
    }

    [Fact]
    public async Task AnOpenDamageShowsAlsoInAChecklistThatDoesntAskAboutDamages()
    {
        await using var place = await Trailer();
        foreach (var what in new[] { "Scratch", "Dent" })
            await place.Client.Change($"/api/assets/{place.Asset}/add-damage", new JsonObject { ["what"] = what });
        await place.Client.Change($"/api/assets/{place.Asset}/repair-damage", new JsonObject { ["damage"] = 1, ["reason"] = null });

        var run = await place.Run(await place.Client.Change("/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer, show Mileage\nClean: yes / no\n"), test: true)));

        Assert.Equal(["Mileage: not filled in", "Damage 2: Dent"], Known(run));
    }

    // what a checklist wrote an admin corrects; the history keeps each step
    [Fact]
    public async Task AnAdminCorrectsDamages()
    {
        await using var place = await Trailer();
        Task Change(string command, JsonObject input) => place.Client.Change($"/api/assets/{place.Asset}/{command}", input);
        await Change("add-damage", new JsonObject { ["what"] = "Scratch on the left" });
        await Change("correct-damage", new JsonObject { ["damage"] = 1, ["what"] = "Scratch on the right" });
        await Change("repair-damage", new JsonObject { ["damage"] = 1, ["reason"] = null });
        Assert.Equal(0, (int)(await AssetOf(place))["openDamages"]!);
        await Change("reopen-damage", new JsonObject { ["damage"] = 1, ["reason"] = "Only painted over" });

        var asset = await AssetOf(place);
        Assert.Equal(1, (int)asset["openDamages"]!);
        Assert.Equal("Scratch on the right", (string?)asset["damages"]![0]!["what"]);
        Assert.Equal(["Added", "DamageFound", "DamageCorrected", "DamageRepaired", "DamageReopened"],
            asset["history"]!.AsArray().Select(h => (string?)h!["action"]));
        Assert.Equal("Only painted over", (string?)asset["history"]!.AsArray()[^1]!["reason"]);
    }

    // two checklists at once: numbers are never used twice, and what one repaired the other may still find worse
    [Fact]
    public void DamagesKeepTheirNumbers()
    {
        var run = (Tarol.StronglyTypedId.Id<Run>)Guid.NewGuid();
        var reference = Reference.Create("R-1").GetValueOrThrow();
        IReadOnlyList<Damage> After(IReadOnlyList<Damage> damages, DamageFinding finding, int? damage, string what) =>
            AssetDamages.After(damages, [new DamageFound(finding, damage is { } n ? n : Tarol.Options.Option.None, what, [])], DateTimeOffset.UnixEpoch, run, reference).Damages;

        var damages = After(After([], DamageFinding.New, null, "a"), DamageFinding.New, null, "b");
        damages = After(After(damages, DamageFinding.Repaired, 2, ""), DamageFinding.New, null, "c");
        Assert.Equal([1, 2, 3], damages.Select(d => d.Number));
        Assert.Equal([false, true, false], damages.Select(d => d.Repaired));
        Assert.False(After(damages, DamageFinding.Worse, 2, "open again")[1].Repaired);
        Assert.Empty(AssetDamages.After(damages, [new DamageFound(DamageFinding.Repaired, 2, Tarol.Options.Option.None, [])], DateTimeOffset.UnixEpoch, run, reference).Notes);
    }

    [Fact]
    public async Task AnAnswerThatDoesntFitItsFieldIsSaidAtTheStart()
    {
        await using var place = await Trailer();

        await Refused(place, "/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer\nKm: text, updates Mileage\n"), test: true), "AssetFieldKind");
        await Refused(place, "/api/runs/on-asset", place.Start(await place.InTest("Asset is Trailer\nKm: number, updates Kilometres\n"), test: true), "AssetFieldMissing");
    }

    // the phone writes them the same (knownText in checklist.ts reads the same cases)
    [Fact]
    public void AKnownValueReadsTheSameInTheReportAndOnThePhone()
    {
        var cases = (JsonArray)JsonNode.Parse(File.ReadAllText(Path.Combine(WorkbookHost.Root(), "ui", "src", "lib", "fixtures", "known-values.json")))!;
        foreach (var one in cases)
        {
            var known = one!["known"]!;
            var value = new KnownValue((string)known["label"]!, Enum.Parse<FieldKind>((string)known["kind"]!), (string?)known["value"], (string?)known["unit"]);
            Assert.Equal((string?)one["shown"], value.Shown);
        }
    }

    [Fact]
    public void TheReportSaysWhichAssetAndWhatWasKnown()
    {
        var definition = ChecklistParser.Parse("Asset is Trailer\nClean: yes / no").Definition!;
        definition = definition with { Asset = definition.Asset! with { Known = [new("Mileage", FieldKind.WholeNumber, "120500", "km"), new("Remarks", FieldKind.FreeText, null)] } };
        var run = RunReportTests.Run() with { AssetNumber = AssetNumber.Create("HH-TR 101").GetValueOrThrow(), Definition = definition.ToJson(), Answers = [], Trail = [] };

        var content = RunReportContent.From(run, TimeZoneInfo.Utc);

        Assert.Contains(new ReportField("Asset", "HH-TR 101 (Trailer)"), content.Fields);
        Assert.Equal([new("Mileage", "120,500 km"), new("Remarks", "not filled in")], content.Known!);
        Assert.Empty(content.Changed!);
        var changed = RunReportContent.From(run with
        {
            Definition = (definition with { Asset = definition.Asset! with { Updates = [new("km", "mileage", "Mileage", FieldKind.WholeNumber, "km")] } }).ToJson(),
            AssetValues = [new(FieldKey.Create("mileage").GetValueOrThrow(), Tarol.Options.Option.None, 121_000m, Tarol.Options.Option.None, Tarol.Options.Option.None)],
        }, TimeZoneInfo.Utc);
        Assert.Equal([new("Mileage", "121,000 km")], changed.Changed!);
        // a run without an asset says nothing about one
        Assert.DoesNotContain(RunReportContent.From(RunReportTests.Run(), TimeZoneInfo.Utc).Fields, f => f.Label == "Asset");
    }
}
