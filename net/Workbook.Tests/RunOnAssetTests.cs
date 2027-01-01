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
    public void TheAssetsLineIsReadAndPrintedBack(string source)
    {
        var parsed = ChecklistParser.Parse(source + "\n\nPlate: text");

        Assert.Empty(parsed.Diagnostics);
        Assert.Equal(source + "\n\nPlate: text\n", ChecklistPrinter.Print(parsed.Definition!));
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
                ["key"] = key, ["label"] = label, ["kind"] = kind, ["unit"] = unit, ["required"] = false, ["min"] = null, ["max"] = null, ["choices"] = new JsonArray(),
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
            ["key"] = "mileage", ["label"] = "Odometer", ["unit"] = "km", ["required"] = false, ["min"] = null, ["max"] = null, ["choices"] = new JsonArray(),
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
        // a test run through WorkbookHost.Release knows no asset, so this one is done by hand
        var checklist = await place.InTest("Asset is Trailer\nClean: yes / no, optional\n");
        await place.Client.Change("/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 1 });
        var test = await place.Client.Change("/api/runs/on-asset", place.Start(checklist, test: true));
        await place.Client.Change($"/api/runs/{test}/complete-run", []);
        for (var i = 0; i < 100 && (await place.Client.Checklist(checklist))["testRuns"]!.AsArray().Count == 0; i++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        using (var released = await place.Client.PostAs("somebody-else", "admin", $"/api/checklists/{checklist}/release-version", new JsonObject { ["version"] = 1, ["seen"] = new JsonArray(test) }))
            Assert.Equal(HttpStatusCode.NoContent, released.StatusCode);

        await Refused(place, "/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "R-1", ["performedBy"] = "Kim" }, "AssetNeeded");
        var run = await place.Run(await place.Client.Change("/api/runs/on-asset", place.Start(checklist)));
        Assert.False((bool?)run["test"]);
        Assert.Equal(1, (int?)run["checklistVersion"]);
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
        // a run without an asset says nothing about one
        Assert.DoesNotContain(RunReportContent.From(RunReportTests.Run(), TimeZoneInfo.Utc).Fields, f => f.Label == "Asset");
    }
}
