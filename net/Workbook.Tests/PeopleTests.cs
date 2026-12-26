using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tarol.Changes.AspNetCore;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>
/// Who the people are and what IT sets for them (W-47) on the running host: a release's second factor or code by e-mail, names in the
/// report, who sees an address, and who reaches the technical settings.
/// </summary>
public sealed partial class PeopleTests
{
    private const string Ada = "ada@example.com";

    [Fact]
    public async Task AReleaseWithoutASecondFactorIsRefusedAndTheCodeByEMailLetsThisOneThrough()
    {
        var mails = new Mails();
        await using var host = With(mails);
        using var client = host.CreateClient();
        var (checklist, body) = await InTest(client);
        var path = $"/api/checklists/{checklist}/release-version";

        using var refused = await Send(client, path, body, ("X-Dev-Factors", "none"), ("X-Dev-Email", Ada));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Contains("Auth.SecondFactor", refused.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);

        using var asked = await Send(client, "/sign-in-codes", new JsonObject { ["for"] = $"ReleaseVersion:{checklist}" }, ("X-Dev-Factors", "none"), ("X-Dev-Email", Ada));
        var id = (string?)(await Json(asked))["id"];
        var mail = Assert.Single(mails.Sent);
        Assert.Equal(Ada, mail.To);
        var code = SixDigits().Match(mail.Text).Value;

        var wrong = code == "000000" ? "000001" : "000000";
        using var mistyped = await Send(client, path, body, ("X-Dev-Factors", "none"), ("Tarol-Sign-In-Code", $"{id}.{wrong}"));
        Assert.Contains("Auth.CodeWrong", mistyped.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);

        using var released = await Send(client, path, body, ("X-Dev-Factors", "none"), ("Tarol-Sign-In-Code", $"{id}.{code}"));
        Assert.True(released.IsSuccessStatusCode, await released.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, (int?)(await client.Checklist(checklist))["currentVersion"]);

        // the code was for this checklist
        var (other, seen) = await InTest(client, "Another");
        using var elsewhere = await Send(client, $"/api/checklists/{other}/release-version", seen, ("X-Dev-Factors", "none"), ("Tarol-Sign-In-Code", $"{id}.{code}"));
        Assert.Contains("Auth.CodeWrong", elsewhere.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    // the code stands in for the second factor only: who tested is still refused (W-45)
    [Fact]
    public async Task ACodeDoesNotLetATesterRelease()
    {
        var mails = new Mails();
        await using var host = With(mails);
        using var client = host.CreateClient();
        var (checklist, body) = await InTest(client);
        (string, string)[] kim = [("X-Dev-User", "kim"), ("X-Dev-Factors", "none"), ("X-Dev-Email", "kim@example.com")];

        using var asked = await Send(client, "/sign-in-codes", new JsonObject { ["for"] = $"ReleaseVersion:{checklist}" }, kim);
        var typed = $"{(string?)(await Json(asked))["id"]}.{SixDigits().Match(Assert.Single(mails.Sent).Text).Value}";
        using var answer = await Send(client, $"/api/checklists/{checklist}/release-version", body, [.. kim, ("Tarol-Sign-In-Code", typed)]);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    [Theory]
    [InlineData("it", HttpStatusCode.OK)]
    [InlineData("admin", HttpStatusCode.Forbidden)]
    [InlineData("worker", HttpStatusCode.Forbidden)]
    public async Task OnlyITReachesTheTechnicalSettings(string role, HttpStatusCode expected)
    {
        await using var host = WorkbookHost.Start();
        using var client = host.As(role);

        foreach (var page in new[] { "settings", "dead", "projections" })
        {
            using var answer = await client.GetAsync(new Uri($"/api/admin/{page}", UriKind.Relative), TestContext.Current.CancellationToken);
            Assert.Equal(expected, answer.StatusCode);
        }
        // nobody exports or erases a person here: Workbook registers no data subjects (docs/sign-in.md)
        using var subject = await client.GetAsync(new Uri("/api/admin/subjects/kim/export", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, subject.StatusCode);
    }

    [Theory]
    [InlineData("it", true)]
    [InlineData("admin", true)]
    [InlineData("worker", false)]
    public async Task EverybodySeesNamesAndOnlyAdminsAndITTheAddresses(string role, bool address)
    {
        await using var host = WorkbookHost.Start();
        using var client = host.CreateClient();
        using var seen = await Get(client, "/api/me", ("X-Dev-User", "kim"), ("X-Dev-Name", "Kim Berger"), ("X-Dev-Email", "kim@example.com"));

        using var answer = await Get(client, "/api/users?id=kim", ("X-Dev-Roles", role));

        var kim = Assert.Single((await Json(answer))["items"]!.AsArray())!;
        Assert.Equal("Kim Berger", (string?)kim["name"]);
        Assert.Equal(address ? "kim@example.com" : null, (string?)kim["email"]);
    }

    [Fact]
    public async Task TheReportNamesThePeopleTheDirectoryKnowsAndLeavesTheOthersTheirId()
    {
        var report = new Recorded();
        await using var host = WorkbookHost.Start().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.Replace(ServiceDescriptor.Singleton<IRunReport>(report))));
        using var client = host.As("admin,worker,it");
        var (_, run) = await client.AddRun("Names");
        using var seen = await Get(client, "/api/me", ("X-Dev-User", "kim"), ("X-Dev-Name", "Kim Berger"));
        foreach (var (user, value) in new[] { ("kim", "S-1"), ("lee", "S-2") })
        {
            using var answered = await client.PostAs(user, "worker", $"/api/runs/{run}/answer-item",
                new JsonObject { ["item"] = "seal", ["value"] = value, ["note"] = null, ["reason"] = value == "S-2" ? "typo" : null });
            Assert.True(answered.IsSuccessStatusCode, await answered.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        using var pdf = await client.GetAsync(new Uri($"/api/runs/{run}/pdf?trail=true", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.True(pdf.IsSuccessStatusCode);
        var people = report.Run!.Trail.Select(t => t.By.GetValueOrDefault("")).ToArray();
        Assert.Contains("Kim Berger", people);
        Assert.Contains("lee", people);
        Assert.DoesNotContain("kim", people);
        Assert.Equal("lee", Assert.Single(report.Run.Answers).By);
    }

    private static WebApplicationFactory<Program> With(IMailSender mails) =>
        WorkbookHost.Start().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.Replace(ServiceDescriptor.Singleton(mails))));

    // a checklist with a version in test and kim's completed test run; what ada sends to release it
    private static async Task<(string Checklist, JsonObject Body)> InTest(HttpClient client, string title = "People")
    {
        using var policy = await client.PostAs("ida", "it", "/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 1 });
        using var lists = await client.PostAs("ada", "admin", "/api/value-lists/save-value-lists", new JsonObject { ["source"] = "# Docks\n1\n" });
        using var created = await client.PostAs("ada", "admin", "/api/checklists", new JsonObject { ["title"] = title, ["customer"] = null, ["description"] = null });
        var checklist = (string)(await Json(created))["id"]!;
        using var saved = await client.PostAs("ada", "admin", $"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = "Plate: text" });
        using var ready = await client.PostAs("ada", "admin", $"/api/checklists/{checklist}/release-for-testing", []);
        Assert.True(ready.IsSuccessStatusCode);
        var run = await client.CompleteTestRun("kim", checklist, ("plate", "HH-1"));
        return (checklist, new JsonObject { ["version"] = 1, ["seen"] = new JsonArray(run) });
    }

    // as ada, an admin, unless the headers say otherwise
    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, JsonObject body, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        Add(request.Headers, [("X-Dev-Roles", "admin"), .. headers.Any(h => h.Name == "X-Dev-User") ? [] : new[] { ("X-Dev-User", "ada") }, .. headers]);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<HttpResponseMessage> Get(HttpClient client, string path, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        Add(request.Headers, headers);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static void Add(HttpRequestHeaders to, IEnumerable<(string Name, string Value)> headers)
    {
        foreach (var (name, value) in headers)
            to.Add(name, value);
    }

    private static async Task<JsonNode> Json(HttpResponseMessage answer) =>
        JsonNode.Parse(await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

    [GeneratedRegex(@"\b\d{6}\b")]
    private static partial Regex SixDigits();

    private sealed class Mails : IMailSender
    {
        public List<Mail> Sent { get; } = [];

        public Task Send(Mail mail, CancellationToken cancellationToken)
        {
            Sent.Add(mail);
            return Task.CompletedTask;
        }
    }

    private sealed class Recorded : IRunReport
    {
        public RunDetails? Run { get; private set; }

        public byte[] Write(RunDetails run, IReadOnlyDictionary<string, IReadOnlyList<byte[]>> photos, bool trail, IReadOnlyDictionary<string, IReadOnlyList<OtherRun>> elsewhere)
        {
            Run = run;
            return "%PDF"u8.ToArray();
        }
    }
}
