using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Workbook.Tests;

/// <summary>
/// Check assets (W-49) over HTTP: what is filled in is checked against the fields an admin defined, and the asset keeps who changed
/// what. The definitions' own rules are the model's tests (<c>model/tests.tarol</c>).
/// </summary>
public sealed class AssetTests
{
    private static JsonObject Field(string key, string label, string kind, bool required = false, decimal? min = null, decimal? max = null, string? unit = null, params string[] choices) => new()
    {
        ["key"] = key, ["label"] = label, ["kind"] = kind, ["unit"] = unit, ["required"] = required, ["min"] = min, ["max"] = max,
        ["choices"] = new JsonArray([.. choices.Select(c => (JsonNode)c)]),
        ["pattern"] = null, ["meaning"] = null,
    };

    private static JsonObject Value(string field, string? text = null, decimal? number = null, string? date = null, bool? flag = null) =>
        new() { ["field"] = field, ["text"] = text, ["number"] = number, ["date"] = date, ["flag"] = flag };

    private static JsonObject Save(string type, string? reason, params JsonObject[] values) =>
        new() { ["type"] = type, ["values"] = new JsonArray([.. values]), ["reason"] = reason };

    private static async Task<(string Type, string Asset)> Trailer(HttpClient client)
    {
        var type = await client.Change("/api/asset-types", new JsonObject { ["name"] = "Trailer" });
        foreach (var field in new[]
        {
            Field("mileage", "Mileage", "WholeNumber", required: true, min: 0, max: 2_000_000, unit: "km"),
            Field("tread", "Tyre tread", "DecimalNumber", unit: "mm"),
            Field("next-inspection", "Next inspection", "CalendarDate"),
            Field("tail-lift", "Tail lift", "YesNo"),
            Field("status", "Status", "Choice", choices: ["free", "rented"]),
            Field("remarks", "Remarks", "FreeText"),
        })
            await Ok(client, $"/api/asset-types/{type}/add-asset-field", field);
        return (type, await client.Change("/api/assets", new JsonObject { ["type"] = type, ["number"] = "KS-TR 101" }));
    }

    private static async Task Ok(HttpClient client, string path, JsonObject body)
    {
        using var response = await client.Post(path, body, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    private static async Task Refused(HttpClient client, string path, JsonObject body, string code)
    {
        using var response = await client.Post(path, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.False(response.IsSuccessStatusCode, text);
        Assert.Contains(code, text, StringComparison.Ordinal);
    }

    private static async Task<JsonNode> Read(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        return JsonNode.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }

    private static string[] Values(JsonNode asset) =>
        [.. asset["values"]!.AsArray().Select(v => $"{v!["field"]}={v["text"] ?? v["number"] ?? v["date"] ?? v["flag"]}")];

    [Fact]
    public async Task AnAssetKeepsWhoChangedWhatAndOnlyTheFieldsThatWereNamedChange()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (type, asset) = await Trailer(client);
        var save = $"/api/assets/{asset}/save-asset-values";
        await Ok(client, save, Save(type, null, Value("status", text: "free"), Value("mileage", number: 120_500), Value("next-inspection", date: "2027-05-31"),
            Value("tail-lift", flag: false), Value("tread", number: 7.5m)));
        using (var second = await client.PostAs("kim", "admin", save, Save(type, "Rental 4711", Value("status", text: "rented"), Value("mileage", number: 120_500))))
            Assert.True(second.IsSuccessStatusCode);

        var read = await Read(client, $"/api/assets/{asset}");

        // in the order of the type's fields, whatever the order they were sent in
        Assert.Equal(["mileage=120500", "tread=7.5", "next-inspection=2027-05-31", "tail-lift=false", "status=rented"], Values(read));
        var last = read["history"]!.AsArray()[^1]!;
        Assert.Equal(("Filled", "kim", "status", "rented", "Rental 4711"),
            ((string?)last["action"], (string?)last["by"], (string?)last["field"], (string?)last["text"], (string?)last["reason"]));
        // added, five values, and the one that changed: the mileage sent again is no entry
        Assert.Equal(7, read["history"]!.AsArray().Count);

        // the same again is no change, and an empty one empties the field
        await Ok(client, save, Save(type, null, Value("status", text: "rented")));
        await Ok(client, save, Save(type, null, Value("tread")));
        read = await Read(client, $"/api/assets/{asset}");
        Assert.Equal(8, read["history"]!.AsArray().Count);
        Assert.DoesNotContain(Values(read), v => v.StartsWith("tread", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WhatAFieldDoesNotTakeIsRefusedAndNothingOfTheSaveIsStored()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (type, asset) = await Trailer(client);
        foreach (var (value, code) in new[]
        {
            (Value("status", text: "sold"), "NotAChoice"),
            (Value("mileage", number: 1.5m), "NotWhole"),
            (Value("mileage", number: -1), "OutOfLimits"),
            (Value("mileage", number: 2_000_001), "OutOfLimits"),
            (Value("mileage", text: "many"), "WrongKind"),
            (Value("tail-lift", text: "yes"), "WrongKind"),
            (Value("remarks", text: "ok", number: 1), "WrongKind"),
            (Value("tread", number: 0.1234567890123456m), "TooManyDigits"),
            (Value("colour", text: "red"), "NoSuchField"),
            (Value("next-inspection", date: "2027-06-01"), "FieldTwice"),
        })
            await Refused(client, $"/api/assets/{asset}/save-asset-values", Save(type, null, Value("next-inspection", date: "2027-05-31"), value), code);

        Assert.Empty(Values(await Read(client, $"/api/assets/{asset}")));
    }

    // what was written before the pattern stays and is something to do; a new text has to fit it
    [Fact]
    public async Task ATextIsWrittenAsItsFieldAsks()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (type, asset) = await Trailer(client);
        var save = $"/api/assets/{asset}/save-asset-values";
        await Ok(client, save, Save(type, null, Value("remarks", text: "old")));
        var patterned = Field("remarks", "Remarks", "FreeText");
        patterned.Remove("kind");
        patterned["pattern"] = "LS-[0-9]{5}";
        patterned["meaning"] = "LS- and five digits";
        await Ok(client, $"/api/asset-types/{type}/change-asset-field", patterned);

        await Ok(client, save, Save(type, null, Value("remarks", text: "old"), Value("mileage", number: 10)));
        await Refused(client, save, Save(type, null, Value("remarks", text: "LS-123")), "WrittenOtherwise");
        await Ok(client, save, Save(type, null, Value("remarks", text: "ls-12345")));
        Assert.Equal(["mileage=10", "remarks=ls-12345"], Values(await Read(client, $"/api/assets/{asset}")));
    }

    [Fact]
    public async Task ARetiredFieldKeepsItsValueAndAStricterOneBlocksNoOther()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (type, asset) = await Trailer(client);
        var save = $"/api/assets/{asset}/save-asset-values";
        await Ok(client, save, Save(type, null, Value("remarks", text: "new floor"), Value("status", text: "rented")));
        await Ok(client, $"/api/asset-types/{type}/retire-asset-field", new JsonObject { ["key"] = "remarks" });
        var stricter = Field("status", "Status", "Choice", choices: ["free", "in the workshop"]);
        stricter.Remove("kind");
        await Ok(client, $"/api/asset-types/{type}/change-asset-field", stricter);

        await Refused(client, save, Save(type, null, Value("remarks", text: "old floor")), "FieldNotUsed");
        // the form sends what it holds: the value that no longer fits stays, and the other field is saved
        await Ok(client, save, Save(type, null, Value("mileage", number: 10), Value("status", text: "rented")));
        Assert.Equal(["mileage=10", "status=rented", "remarks=new floor"], Values(await Read(client, $"/api/assets/{asset}")));
        // changed away from it, it can't come back; the retired field can be emptied
        await Ok(client, save, Save(type, null, Value("status", text: "free"), Value("remarks")));
        await Refused(client, save, Save(type, null, Value("status", text: "rented")), "NotAChoice");
        Assert.Equal(["mileage=10", "status=free"], Values(await Read(client, $"/api/assets/{asset}")));
    }

    [Fact]
    public async Task AnAssetIsCheckedAgainstItsOwnTypeOnly()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (_, asset) = await Trailer(client);
        var forklift = await client.Change("/api/asset-types", new JsonObject { ["name"] = "Forklift" });
        await Ok(client, $"/api/asset-types/{forklift}/add-asset-field", Field("colour", "Colour", "FreeText"));

        await Refused(client, $"/api/assets/{asset}/save-asset-values", Save(forklift, null, Value("colour", text: "red")), "OtherType");
    }

    // the cases both sides decide: the app's tests read them too (ui/src/lib/assets.test.ts)
    [Fact]
    public async Task TheServerAndTheAppSayTheSameAboutAValue()
    {
        await using var host = WorkbookHost.Start();
        // as the host reads a request
        var json = host.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var fixture = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(WorkbookHost.Root(), "ui", "src", "lib", "fixtures", "asset-values.json"), TestContext.Current.CancellationToken))!;
        var fields = fixture["fields"].Deserialize<IReadOnlyList<AssetField>>(json)!;
        Assert.All(fixture["cases"]!.AsArray(), c =>
        {
            var value = c!["value"].Deserialize<FieldValue>(json)!;
            Assert.Equal((string?)c["problem"], AssetFields.ProblemOf(fields.Single(f => f.Key == value.Field), value).ToString());
        });
    }

    // a worker looks; what is known about an asset changes through admins, and later through a completed checklist
    [Fact]
    public async Task AWorkerReadsAssetsAndChangesNone()
    {
        await using var host = WorkbookHost.Start();
        using var admin = host.As("admin");
        using var worker = host.As("worker");
        var (type, asset) = await Trailer(admin);

        Assert.Equal("KS-TR 101", (string?)(await Read(worker, $"/api/assets/{asset}"))["number"]);
        foreach (var (path, body) in new[]
        {
            ("/api/asset-types", new JsonObject { ["name"] = "Forklift" }),
            ("/api/assets", new JsonObject { ["type"] = type, ["number"] = "KS-TR 102" }),
            ($"/api/assets/{asset}/save-asset-values", Save(type, null, Value("status", text: "free"))),
            ($"/api/assets/{asset}/retire-asset", []),
            ($"/api/assets/{asset}/add-damage", new JsonObject { ["what"] = "Scratch" }),
            ($"/api/assets/{asset}/repair-damage", new JsonObject { ["damage"] = 1, ["reason"] = null }),
        })
        {
            using var response = await worker.Post(path, body, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Theory]
    [InlineData(" KS-TR 101")]
    [InlineData("KS-TR 101 ")]
    [InlineData("")]
    public async Task ANumberWithSpacesAroundItIsRefusedAsItWouldBeASecondTrailer(string number)
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin");
        var (type, _) = await Trailer(client);

        using var response = await client.Post("/api/assets", new JsonObject { ["type"] = type, ["number"] = number }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
