using System.Net;
using System.Text.Json;

namespace Workbook.Tests;

/// <summary>
/// What a caller reads by an id is granted first, also by the entries Workbook writes itself (the PDF, the other runs): Tarol
/// 0.8.0-beta.4 closed a read by id that asked too little (W-38). Workbook has none of those entries; this holds for the ones it has.
/// </summary>
public sealed class AccessTests
{
    [Fact]
    public async Task KnowingAnIdReadsNothingWithoutTheGrant()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = WorkbookHost.Start();
        using var both = host.As("admin,worker");
        var (checklist, run) = await both.AddRun("Inbound");
        using var added = await both.PostPhoto(run, "damage-1.jpg", cancellationToken);
        var answer = await added.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(added.IsSuccessStatusCode, answer);
        var photo = JsonDocument.Parse(answer).RootElement.GetProperty("id").GetString();

        string[] entries =
        [
            $"/api/checklists/{checklist}", $"/api/runs/{run}", $"/api/runs/{run}/pdf", $"/api/runs/{run}/elsewhere?item=seal&value=S-1",
            $"/api/run-photos/{photo}", $"/api/run-photos/{photo}/photo", "/api/value-lists",
        ];
        using var worker = host.As("worker");
        using var stranger = host.As("visitor");
        foreach (var entry in entries)
        {
            using var read = await worker.GetAsync(entry, cancellationToken);
            Assert.True(read.IsSuccessStatusCode, $"{entry}: the worker reads it, got {(int)read.StatusCode}");
            using var refused = await stranger.GetAsync(entry, cancellationToken);
            Assert.True(refused.StatusCode == HttpStatusCode.Forbidden, $"{entry}: a caller without a grant got {(int)refused.StatusCode}");
        }
    }
}
