using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>The history of a checklist (W-47) on PostgreSQL: it is kept over a restart.</summary>
[Trait("Category", "Integration")]
public sealed class HistoryStorageTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder(TestImages.Postgres).Build();

    public async ValueTask InitializeAsync()
    {
        TestImages.UseMirror();
        await database.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task TheHistoryIsKept()
    {
        string checklist;
        await using (var first = Host())
        {
            using var client = first.As("admin");
            checklist = await client.Change("/api/checklists", new JsonObject { ["title"] = "Inbound", ["customer"] = null, ["description"] = null });
        }
        await using var second = Host();
        using var admin = second.As("admin");
        await admin.Change($"/api/checklists/{checklist}/rename-checklist", new JsonObject { ["title"] = "Inbound, chilled" });
        var rows = await admin.History(checklist, "checklist.renamed");
        Assert.Equal(["checklist.created", "checklist.renamed"], rows.Select(r => (string)r!["event"]!).Distinct().Order());
    }

    private WebApplicationFactory<Program> Host() => WorkbookHost.Start(
        ("ConnectionStrings:Workbook", database.GetConnectionString()),
        (WorkbookFiles.MasterKey, Convert.ToBase64String(new byte[32])),
        ("Tarol:Files:Links:Keys:0", new string('k', 48)));
}
