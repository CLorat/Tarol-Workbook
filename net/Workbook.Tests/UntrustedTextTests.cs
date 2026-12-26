using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>
/// Text the event store can't keep, on PostgreSQL (W-38): U+0000 was a 500, and text that starts like Tarol's sealed fields
/// (<c>tdp1.</c>) was stored and then stopped every list for everyone. Both are a 400 on their field since Tarol 0.8.0-beta.4.
/// </summary>
[Trait("Category", "Integration")]
public sealed class UntrustedTextTests : IAsyncLifetime
{
    private const string Nul = "before\0after";
    private const string Reserved = "tdp1.anything a person may type";
    private const string OtherTenant = "0193f3c2-5a00-7000-8000-0000000000bb";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder(TestImages.Postgres).Build();

    public async ValueTask InitializeAsync()
    {
        TestImages.UseMirror();
        await database.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task TextTheStoreCannotKeepIsRefusedAtItsFieldAndTheListsGoOn()
    {
        await using var host = Host();
        using var client = host.As("admin,worker");
        var (checklist, run) = await client.AddRun("Inbound");

        foreach (var (text, code) in new[] { (Nul, "Text.Nul"), (Reserved, "Text.Reserved") })
        {
            await Refused(client, "/api/checklists", new JsonObject { ["title"] = text, ["customer"] = null, ["description"] = null }, "title", code);
            await Refused(client, "/api/checklists", new JsonObject { ["title"] = "Other", ["customer"] = text, ["description"] = null }, "customer", code);
            await Refused(client, "/api/checklists", new JsonObject { ["title"] = "Other", ["customer"] = null, ["description"] = text }, "description", code);
            await Refused(client, $"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = text }, "draft", code);
            await Refused(client, "/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = text, ["performedBy"] = "Kim" }, "reference", code);
            await Refused(client, "/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "LS-2", ["performedBy"] = text }, "performedBy", code);
            await Refused(client, $"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "seal", ["value"] = text, ["note"] = null, ["reason"] = null }, "value", code);
            await Refused(client, $"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "seal", ["value"] = "S-1", ["note"] = text, ["reason"] = null }, "note", code);
        }
        await Refused(client, $"/api/runs/{run}/cancel-run", new JsonObject { ["reason"] = Nul }, "cancelReason", "Text.Nul");
        // the lists' text starts with "# ", so only U+0000 can reach the store in it
        await Refused(client, "/api/value-lists/save-value-lists", new JsonObject { ["source"] = $"# Docks\n{Nul}\n" }, "source", "Text.Nul");

        // nothing of it is stored, and the lists' projections follow what comes after
        await client.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "seal", ["value"] = "S-1", ["note"] = null, ["reason"] = null });
        var row = await Row(client, $"/api/runs?test=false&checklist={checklist}", r => r.GetProperty("answerCount").GetInt32() == 1);
        Assert.Equal("LS-1", row.GetProperty("reference").GetString());
    }

    [Fact]
    public async Task AnUnusualTextIsNotRefused()
    {
        await using var host = Host();
        using var client = host.As("admin,worker");
        var (checklist, run) = await client.AddRun("Inbound");

        // a scanned code's separators, and the prefix where it is no start
        const string scanned = "[)>\u001e06\u001dP123\u001dtdp1.4711\u001e\u0004";
        await client.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "seal", ["value"] = scanned, ["note"] = null, ["reason"] = null });

        var row = await Row(client, $"/api/runs?test=false&checklist={checklist}", r => r.GetProperty("answerCount").GetInt32() == 1);
        Assert.Equal(scanned, row.GetProperty("answers")[0].GetProperty("value").GetString());
    }

    [Fact]
    public async Task TheProjectionsQuarantineIsCreatedByTheHostAndEmpty()
    {
        await using var host = Host();
        using var client = host.As("admin,worker");
        var (checklist, _) = await client.AddRun("Inbound");
        await Row(client, $"/api/runs?test=false&checklist={checklist}", _ => true);

        await using var connection = new NpgsqlConnection(database.GetConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM tarol.projection_quarantine", connection);
        Assert.Equal(0L, await count.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnotherTenantFindsNoRunByItsId()
    {
        await using var host = Host();
        using var client = host.As("admin,worker");
        var (checklist, run) = await client.AddRun("Inbound");
        await using var other = Host(OtherTenant);
        using var stranger = other.As("admin,worker");

        foreach (var entry in new[] { $"/api/checklists/{checklist}", $"/api/runs/{run}", $"/api/runs/{run}/pdf", $"/api/runs/{run}/elsewhere?item=seal&value=S-1" })
        {
            using var own = await client.GetAsync(entry, TestContext.Current.CancellationToken);
            Assert.True(own.IsSuccessStatusCode, $"{entry}: {(int)own.StatusCode}");
            using var refused = await stranger.GetAsync(entry, TestContext.Current.CancellationToken);
            Assert.True(refused.StatusCode == HttpStatusCode.NotFound, $"{entry}: another tenant got {(int)refused.StatusCode}");
        }
    }

    private WebApplicationFactory<Program> Host(string tenant = DevelopmentSignInOptions.DefaultTenant) => WorkbookHost.Start(
        ("ConnectionStrings:Workbook", database.GetConnectionString()),
        (WorkbookFiles.MasterKey, Convert.ToBase64String(new byte[32])),
        ("Tarol:Files:Links:Keys:0", new string('k', 48)),
        ("Workbook:Dev:Tenant", tenant));

    private static async Task Refused(HttpClient client, string path, JsonObject body, string field, string code)
    {
        using var response = await client.Post(path, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{path} {field} {code}: {(int)response.StatusCode} {text}");
        var codes = JsonDocument.Parse(text).RootElement.GetProperty("errors").GetProperty(field);
        Assert.Equal(code, Assert.Single(codes.EnumerateArray()).GetString());
    }

    // the list's only row once it is as expected: a list lags its changes
    private static async Task<JsonElement> Row(HttpClient client, string path, Func<JsonElement, bool> expected)
    {
        var last = "";
        for (var tries = 0; tries < 100; tries++)
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
            last = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            if (response.IsSuccessStatusCode && JsonDocument.Parse(last).RootElement.GetProperty("items") is var items
                && items.GetArrayLength() == 1 && expected(items[0]))
                return items[0];
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        throw new InvalidOperationException($"{path} never showed the row: {last}");
    }
}
