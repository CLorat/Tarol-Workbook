using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Workbook.Tests;

/// <summary>The host as Program.cs builds it, over HTTP in the test's process: in Development, where <c>X-Dev-Roles</c> asks for a role.</summary>
internal static class WorkbookHost
{
    /// <summary>The host with the settings.</summary>
    /// <param name="settings">Its configuration, beside Development's.</param>
    /// <returns>The host; it starts with its first client.</returns>
    public static WebApplicationFactory<Program> Start(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            foreach (var (key, value) in settings)
                b.UseSetting(key, value);
        });

    /// <summary>A client whose requests ask for the roles.</summary>
    /// <param name="host">The host.</param>
    /// <param name="roles">The roles, comma-separated.</param>
    /// <returns>The client.</returns>
    public static HttpClient As(this WebApplicationFactory<Program> host, string roles)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Dev-Roles", roles);
        return client;
    }

    /// <summary>Posts JSON.</summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The entry.</param>
    /// <param name="body">The input.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> Post(this HttpClient client, string path, JsonObject body, CancellationToken cancellationToken)
    {
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return await client.PostAsync(path, content, cancellationToken);
    }

    /// <summary>Sends a change that must succeed.</summary>
    /// <param name="client">The client.</param>
    /// <param name="path">The entry.</param>
    /// <param name="body">The input.</param>
    /// <returns>The id it answers.</returns>
    public static async Task<string> Change(this HttpClient client, string path, JsonObject body)
    {
        using var response = await client.Post(path, body, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode} {text}");
        return text.Length == 0 ? "" : JsonDocument.Parse(text).RootElement.GetProperty("id").GetString()!;
    }

    /// <summary>Takes a checklist's draft through its way to work (W-45): IT asks for one test run, "tester" does it, "releaser" releases it.</summary>
    /// <param name="client">The client.</param>
    /// <param name="checklist">The checklist.</param>
    /// <param name="answers">The test run's answers, as many as the checklist requires.</param>
    /// <returns>The test run's id.</returns>
    public static async Task<string> Release(this HttpClient client, string checklist, params (string Item, string Value)[] answers)
    {
        await client.ChangeAs("ida", "it", "/api/test-policies/set-required-test-runs", new JsonObject { ["requiredTestRuns"] = 1 });
        await client.ChangeAs("ada", "admin", $"/api/checklists/{checklist}/release-for-testing", new JsonObject());
        var version = (int)(await client.Checklist(checklist))["candidateVersion"]!;
        var run = await client.CompleteTestRun("tester", checklist, answers);
        await client.ChangeAs("releaser", "admin", $"/api/checklists/{checklist}/release-version", new JsonObject { ["version"] = version, ["seen"] = new JsonArray(run) });
        return run;
    }

    /// <summary>Starts, answers and completes a test run, and waits until its checklist counts it (a reaction).</summary>
    /// <param name="client">The client.</param>
    /// <param name="user">Who tests.</param>
    /// <param name="checklist">The checklist.</param>
    /// <param name="answers">The answers.</param>
    /// <returns>The run's id.</returns>
    public static async Task<string> CompleteTestRun(this HttpClient client, string user, string checklist, params (string Item, string Value)[] answers)
    {
        var run = await client.ChangeAs(user, "worker", "/api/runs/test", new JsonObject { ["checklist"] = checklist, ["reference"] = "T-1", ["performedBy"] = user });
        foreach (var (item, value) in answers)
            await client.ChangeAs(user, "worker", $"/api/runs/{run}/answer-item", new JsonObject { ["item"] = item, ["value"] = value, ["note"] = null, ["reason"] = null });
        await client.ChangeAs(user, "worker", $"/api/runs/{run}/complete-run", new JsonObject());
        for (var i = 0; i < 100; i++)
        {
            if ((await client.Checklist(checklist))["testRuns"]!.AsArray().Any(t => (string?)t!["run"] == run))
                return run;
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
        throw new InvalidOperationException("The test run was not counted within 10 s.");
    }

    /// <summary>The checklist's view, as an admin reads it.</summary>
    /// <param name="client">The client.</param>
    /// <param name="checklist">The checklist.</param>
    /// <returns>The view.</returns>
    public static async Task<JsonNode> Checklist(this HttpClient client, string checklist)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/checklists/{checklist}", UriKind.Relative));
        request.Headers.Add("X-Dev-Roles", "admin");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return JsonNode.Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Reads a checklist's history once it has reached the event: the log follows the store, and right after the first start it answers 503.</summary>
    /// <param name="client">An admin's client.</param>
    /// <param name="checklist">The checklist.</param>
    /// <param name="until">The event's alias.</param>
    /// <returns>The rows, the newest first.</returns>
    public static async Task<JsonArray> History(this HttpClient client, string checklist, string until)
    {
        for (var tries = 0; ; tries++)
        {
            using var response = await client.GetAsync($"/api/history?target={checklist}", TestContext.Current.CancellationToken);
            var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var rows = JsonNode.Parse(text)!["items"]!.AsArray();
                if (rows.Any(r => (string?)r!["event"] == until))
                    return rows;
            }
            else
            {
                Assert.Equal(System.Net.HttpStatusCode.ServiceUnavailable, response.StatusCode);
            }
            Assert.True(tries < 200, $"no {until} within 10 s: {(int)response.StatusCode} {text}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Sends a change as another person, whatever the client's own headers say.</summary>
    /// <param name="client">The client.</param>
    /// <param name="user">Who.</param>
    /// <param name="roles">With which roles.</param>
    /// <param name="path">The entry.</param>
    /// <param name="body">The input.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> PostAs(this HttpClient client, string user, string roles, string path, JsonObject body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Dev-User", user);
        request.Headers.Add("X-Dev-Roles", roles);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<string> ChangeAs(this HttpClient client, string user, string roles, string path, JsonObject body)
    {
        using var response = await client.PostAs(user, roles, path, body);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{path} as {user}: {(int)response.StatusCode} {text}");
        return text.Length == 0 ? "" : JsonDocument.Parse(text).RootElement.TryGetProperty("id", out var id) ? id.GetString()! : "";
    }

    /// <summary>A published checklist with a text and a photo question, and a run of it.</summary>
    /// <param name="client">A client that may do both.</param>
    /// <param name="title">The checklist's title.</param>
    /// <returns>The checklist's and the run's id.</returns>
    public static async Task<(string Checklist, string Run)> AddRun(this HttpClient client, string title)
    {
        // StartRun reads the tenant's value lists
        await client.Change("/api/value-lists/save-value-lists", new JsonObject { ["source"] = "# Docks\n1\n2\n" });
        var checklist = await client.Change("/api/checklists", new JsonObject { ["title"] = title, ["customer"] = null, ["description"] = null });
        await client.Change($"/api/checklists/{checklist}/save-draft", new JsonObject { ["draft"] = "Seal: text, unique across runs\nPhoto of the damage: photo, optional\n" });
        await client.Release(checklist, ("seal", "tested"));
        var run = await client.Change("/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "LS-1", ["performedBy"] = "Kim" });
        return (checklist, run);
    }

    /// <summary>Posts a photo for the run's photo question of <see cref="AddRun"/>.</summary>
    /// <param name="client">The client.</param>
    /// <param name="run">The run.</param>
    /// <param name="fileName">The photo's name on the phone.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="item">The photo question.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> PostPhoto(this HttpClient client, string run, string fileName, CancellationToken cancellationToken, string item = "photo-of-the-damage")
    {
        using var form = new MultipartFormDataContent();
        var input = new JsonObject { ["run"] = run, ["item"] = item };
        form.Add(new StringContent(input.ToJsonString(), Encoding.UTF8, "application/json"), "input");
        var picture = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(Root(), "ui", "e2e", "fixtures", "damage-1.jpg"), cancellationToken));
        picture.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(picture, "photo", fileName);
        return await client.PostAsync("/api/run-photos", form, cancellationToken);
    }

    /// <summary>The repository's folder.</summary>
    /// <returns>Its path.</returns>
    public static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tarol.json")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("tarol.json not found above " + AppContext.BaseDirectory);
    }
}
