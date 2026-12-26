using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Workbook.Hosting.Pdf;

namespace Workbook.Tests;

/// <summary>
/// Test runs and the release (W-45) as the running host does them: who may, and the reaction that counts a test run. The rules
/// themselves are the model's tests.
/// </summary>
public sealed class TestRunTests
{
    [Fact]
    public async Task SomebodyWhoTestedCantReleaseAndSomebodyElseCan()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin,worker,it");
        var checklist = await Tested(client);
        var run = await client.CompleteTestRun("kim", checklist, ("plate", "HH-1"));
        var release = new JsonObject { ["version"] = 1, ["seen"] = new JsonArray(run) };

        // kim is an admin too, and still not the one who releases what kim tested
        using var tester = await client.PostAs("kim", "admin,worker", $"/api/checklists/{checklist}/release-version", release);
        Assert.Equal(HttpStatusCode.Forbidden, tester.StatusCode);
        Assert.Contains("TesterReleases", await tester.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);

        using var other = await client.PostAs("ada", "admin", $"/api/checklists/{checklist}/release-version", release);
        Assert.True(other.IsSuccessStatusCode, await other.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ada", (string?)(await client.Checklist(checklist))["publishedBy"]);
    }

    [Theory]
    [InlineData("admin", HttpStatusCode.Forbidden)]
    [InlineData("worker", HttpStatusCode.Forbidden)]
    [InlineData("it", HttpStatusCode.OK)]
    public async Task OnlyITSaysHowManyTestRunsAVersionNeedsAndWhetherTestersRelease(string role, HttpStatusCode expected)
    {
        await using var host = WorkbookHost.Start();
        using var client = host.CreateClient();

        using var answer = await client.PostAs("somebody", role, "/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 2 });
        using var testers = await client.PostAs("somebody", role, "/api/test-policies/set-tester-may-release", new JsonObject { ["testerMayRelease"] = true });

        Assert.Equal(answer.IsSuccessStatusCode, testers.IsSuccessStatusCode);
        Assert.Equal(expected == HttpStatusCode.OK, answer.IsSuccessStatusCode);
        Assert.Equal(expected == HttpStatusCode.Forbidden, answer.StatusCode == HttpStatusCode.Forbidden);
    }

    // publishing without test runs is the example data's only: no entry, for nobody
    [Fact]
    public async Task ThereIsNoWayAroundTheTestRunsOverHttp()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin,worker,it");
        var checklist = await Tested(client);

        using var answer = await client.PostAs("ada", "admin,worker,it", $"/api/checklists/{checklist}/publish-checklist", []);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task ATestRunsPdfSaysSoAndItsFileToo()
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As("admin,worker,it");
        var checklist = await Tested(client);
        var run = await client.CompleteTestRun("kim", checklist, ("plate", "HH-1"));

        using var pdf = await client.GetAsync(new Uri($"/api/runs/{run}/pdf", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.StartsWith("test-", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyATestRunsReportIsMarked(bool test)
    {
        RunReport.Configure(new ConfigurationBuilder().Build());
        var run = RunReportTests.Run([]) with { Test = test };

        Assert.Equal(test, RunReportContent.From(run, TimeZoneInfo.Utc).Test);
        Assert.NotEmpty(RunReport.Write(run, TimeZoneInfo.Utc));
    }

    // a checklist with one question in test, and IT asking for one test run
    private static async Task<string> Tested(HttpClient client)
    {
        await client.Change("/api/value-lists/save-value-lists", new JsonObject { ["source"] = "# Docks\n1\n" });
        await client.Change("/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 1 });
        var checklist = await client.Change("/api/checklists", new JsonObject { ["title"] = "Tested", ["customer"] = null, ["description"] = null });
        await client.Change($"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = "Plate: text\n" });
        await client.Change($"/api/checklists/{checklist}/release-for-testing", []);
        return checklist;
    }
}
