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
        await client.Change($"/api/checklists/{checklist}/publish-checklist", new JsonObject());
        var run = await client.Change("/api/runs", new JsonObject { ["checklist"] = checklist, ["reference"] = "LS-1", ["performedBy"] = "Kim" });
        return (checklist, run);
    }

    /// <summary>Posts a photo for the run's photo question of <see cref="AddRun"/>.</summary>
    /// <param name="client">The client.</param>
    /// <param name="run">The run.</param>
    /// <param name="fileName">The photo's name on the phone.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> PostPhoto(this HttpClient client, string run, string fileName, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent();
        var input = new JsonObject { ["run"] = run, ["item"] = "photo-of-the-damage" };
        form.Add(new StringContent(input.ToJsonString(), Encoding.UTF8, "application/json"), "input");
        var picture = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(Root(), "ui", "e2e", "fixtures", "damage-1.jpg"), cancellationToken));
        picture.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(picture, "photo", fileName);
        return await client.PostAsync("/api/run-photos", form, cancellationToken);
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tarol.json")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("tarol.json not found above " + AppContext.BaseDirectory);
    }
}
