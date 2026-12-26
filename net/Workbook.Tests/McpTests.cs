using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Workbook.Tests;

/// <summary>The MCP server (W-41) with the SDK's own client: what the tools read and write, and that nobody gets more than /api gives.</summary>
public sealed class McpTests
{
    private const string Text = "# Arrival\nSeal: text\nTemperature: number °C 2..7\n";
    private const string Directory = "72f988bf-86f1-41af-91ab-2d7cd011db47";
    private const string ClientId = "11111111-2222-4333-8444-555555555555";
    private const string Address = "https://workbook.test/mcp";

    private static WebApplicationFactory<Program> Host() => WorkbookHost.Start(("Workbook:Mcp:Enabled", "true"));

    private static Task<McpClient> Connect(HttpClient http) =>
        McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") }, http),
            cancellationToken: TestContext.Current.CancellationToken);

    private static async Task<(string Text, bool Error)> Call(McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken);
        return (Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text, result.IsError ?? false);
    }

    private static async Task<JsonObject> Read(McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var (text, error) = await Call(client, tool, arguments);
        Assert.False(error, text);
        return JsonNode.Parse(text)!.AsObject();
    }

    [Fact]
    public async Task OffersReadingAndCreatingOnly()
    {
        await using var host = Host();
        using var http = host.As("admin");
        await using var client = await Connect(http);
        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["checklist_language", "create_checklist", "get_checklist", "get_run", "list_checklists", "list_runs"], tools.Select(t => t.Name).Order());
        Assert.Equal(["create_checklist"], tools.Where(t => t.ProtocolTool.Annotations?.ReadOnlyHint != true).Select(t => t.Name));
    }

    [Fact]
    public async Task CreatesADraftWithItsText()
    {
        await using var host = Host();
        using var http = host.As("admin");
        await using var client = await Connect(http);
        var created = await Read(client, "create_checklist", new() { ["title"] = "Kühlware Müller", ["text"] = Text, ["customer"] = "Müller GmbH" });
        var id = (string)created["id"]!;
        Assert.EndsWith($"/#/checklists/{id}/edit", (string?)created["link"], StringComparison.Ordinal);

        var checklist = await Read(client, "get_checklist", new() { ["id"] = id });
        Assert.Equal(("Kühlware Müller", "Müller GmbH", "Draft", Text), ((string)checklist["title"]!, (string)checklist["customer"]!, (string)checklist["state"]!, (string)checklist["draft"]!));
        Assert.Equal(0, (int)checklist["currentVersion"]!);

        // the title is taken: the same refusal as in the app
        var (again, error) = await Call(client, "create_checklist", new() { ["title"] = "Kühlware Müller", ["text"] = Text });
        Assert.True(error);
        Assert.Contains("TitleTaken", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATextWithMistakesCreatesNothing()
    {
        await using var host = Host();
        using var http = host.As("admin");
        await using var client = await Connect(http);
        var (answer, error) = await Call(client, "create_checklist", new() { ["title"] = "Broken", ["text"] = "Seal: text\nTemperature: numbr\n" });
        Assert.True(error);
        Assert.Contains("\"line\":2", answer, StringComparison.Ordinal);
        Assert.Equal(0, (int)(await Read(client, "list_checklists"))["total"]!);
    }

    [Fact]
    public async Task ReadsARunWithItsQuestions()
    {
        await using var host = Host();
        using var http = host.As("admin,worker");
        var (checklist, run) = await http.AddRun("Inbound");
        await http.Change($"/api/runs/{run}/answer-item", new JsonObject { ["item"] = "seal", ["value"] = "S-1", ["note"] = null, ["reason"] = null });
        await using var client = await Connect(http);

        var read = await Read(client, "get_run", new() { ["id"] = run });
        var answer = Assert.Single(read["answers"]!.AsArray())!;
        Assert.Equal(("Seal", "S-1"), ((string)answer["question"]!, (string)answer["value"]!));
        Assert.False(read.ContainsKey("definition"));

        // the list is a read model that follows the change
        JsonObject runs;
        for (var tries = 0; (int)(runs = await Read(client, "list_runs", new() { ["checklist"] = checklist }))["total"]! == 0 && tries < 100; tries++)
            await Task.Delay(50, TestContext.Current.CancellationToken);
        var row = Assert.Single(runs["items"]!.AsArray())!.AsObject();
        Assert.Equal((run, "LS-1"), ((string)row["id"]!, (string)row["reference"]!));
        Assert.False(row.ContainsKey("answers"));
        Assert.Equal(0, (int)(await Read(client, "list_runs", new() { ["state"] = "Completed" }))["total"]!);
    }

    [Fact]
    public async Task ACallerGetsWhatTheirRoleGivesInTheApp()
    {
        await using var host = Host();
        using var admin = host.As("admin");
        var checklist = await admin.Change("/api/checklists", new JsonObject { ["title"] = "Inbound", ["customer"] = null, ["description"] = null });

        using var worker = host.As("worker");
        await using var reads = await Connect(worker);
        Assert.Equal("Inbound", (string?)(await Read(reads, "get_checklist", new() { ["id"] = checklist }))["title"]);
        Assert.True((await Call(reads, "create_checklist", new() { ["title"] = "Mine", ["text"] = Text })).Error);

        using var visitor = host.As("visitor");
        await using var stranger = await Connect(visitor);
        foreach (var (tool, arguments) in new (string, Dictionary<string, object?>?)[]
        {
            ("list_checklists", null), ("list_runs", null), ("checklist_language", null), ("get_checklist", new() { ["id"] = checklist }),
            ("create_checklist", new() { ["title"] = "Mine", ["text"] = Text }),
        })
        {
            var (answer, error) = await Call(stranger, tool, arguments);
            Assert.True(error, $"{tool}: {answer}");
            Assert.Contains("role does not allow", answer, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task IsOffUnlessTurnedOn()
    {
        await using var host = WorkbookHost.Start();
        using var http = host.As("admin");
        using var response = await http.PostAsync("/mcp", JsonContent("{}"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("a shared test user", "Workbook:TestUser:User", "test", "Workbook:EntraId")]
    [InlineData("Entra ID without the address", "Workbook:EntraId:ClientId", ClientId, "Workbook:Mcp:Url")]
    public void DoesNotStartWithoutPeopleOrAddress(string why, string key, string value, string named)
    {
        using var host = WorkbookHost.Start(("Workbook:Mcp:Enabled", "true"), ("Workbook:InMemory", "true"), ("Workbook:EntraId:TenantId", Directory), (key, value))
            .WithWebHostBuilder(b => b.UseEnvironment("Staging"));
        var refused = Assert.Throws<InvalidOperationException>(() => host.CreateClient());
        Assert.True(refused.Message.Contains(named, StringComparison.Ordinal), $"{why}: {refused.Message}");
    }

    [Fact]
    public async Task WithEntraIdAClientLearnsWhereToSignIn()
    {
        using var key = RSA.Create(2048);
        await using var host = EntraHost(key);
        using var http = host.CreateClient();
        using var refused = await http.PostAsync("/mcp", JsonContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}"""), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        const string metadata = "https://workbook.test/.well-known/oauth-protected-resource/mcp";
        Assert.Contains(metadata, refused.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);

        // the proxy speaks http to the host; the document has the public address all the same
        var document = JsonNode.Parse(await http.GetStringAsync(new Uri(metadata).AbsolutePath, TestContext.Current.CancellationToken))!;
        Assert.Equal(Address, (string?)document["resource"]);
        Assert.Equal($"https://login.microsoftonline.com/{Directory}/v2.0", (string?)document["authorization_servers"]![0]);
        Assert.Equal($"{Address}/access_as_user", (string?)document["scopes_supported"]![0]);
    }

    [Fact]
    public async Task WithEntraIdTheTokensAppRolesDecide()
    {
        using var key = RSA.Create(2048);
        await using var host = EntraHost(key);
        using var admin = host.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, "admin", ClientId));
        await using var writes = await Connect(admin);
        var created = await Read(writes, "create_checklist", new() { ["title"] = "Inbound", ["text"] = Text });
        Assert.StartsWith("https://workbook.test/#/checklists/", (string?)created["link"], StringComparison.Ordinal);

        using var worker = host.CreateClient();
        worker.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, "worker", ClientId));
        await using var reads = await Connect(worker);
        Assert.Equal("Inbound", (string?)(await Read(reads, "get_checklist", new() { ["id"] = (string)created["id"]! }))["title"]);
        Assert.True((await Call(reads, "create_checklist", new() { ["title"] = "Mine", ["text"] = Text })).Error);

        // a token the directory issued for another API is none
        using var other = host.CreateClient();
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, "admin", "99999999-2222-4333-8444-555555555555"));
        using var refused = await other.PostAsync("/mcp", JsonContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}"""), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    /// <summary>
    /// The history of a checklist (W-47): the person, by name, and the assistant they used. Claude signs people in with the
    /// app's own registration here, so only the way the change came tells it from the app; Copilot has one of its own.
    /// </summary>
    [Fact]
    public async Task TheHistorySaysWhatCameThroughAnAssistant()
    {
        const string copilot = "22222222-2222-4333-8444-555555555555";
        using var key = RSA.Create(2048);
        await using var host = EntraHost(key, ("Workbook:Mcp:Clients:Claude", ClientId), ("Workbook:Mcp:Clients:Microsoft Copilot", copilot));
        using var app = host.CreateClient();
        app.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, "admin", ClientId));
        // a caller can't say it themselves
        app.DefaultRequestHeaders.Add("X-Client", "mcp");
        await using var claude = await Connect(app);
        var throughClaude = (string)(await Read(claude, "create_checklist", new() { ["title"] = "By Claude", ["text"] = Text }))["id"]!;
        await app.Change($"/api/checklists/{throughClaude}/rename-checklist", new JsonObject { ["title"] = "By Claude, renamed" });
        using var other = host.CreateClient();
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(key, "admin", ClientId, copilot));
        await using var assistant = await Connect(other);
        var throughCopilot = (string)(await Read(assistant, "create_checklist", new() { ["title"] = "By Copilot", ["text"] = Text }))["id"]!;

        var rows = await History(app, throughClaude, "checklist.renamed");
        // creating saves the text as a second step, through the assistant too
        Assert.Equal($"mcp:{ClientId}", Client(rows, "checklist.created"));
        Assert.Equal($"mcp:{ClientId}", Client(rows, "checklist.draft_saved"));
        Assert.Equal(ClientId, Client(rows, "checklist.renamed"));
        Assert.Equal($"mcp:{copilot}", Client(await History(app, throughCopilot, "checklist.draft_saved"), "checklist.created"));

        var names = JsonNode.Parse(await app.GetStringAsync("/api/assistants", TestContext.Current.CancellationToken))!.AsArray();
        Assert.Equal([($"mcp:{ClientId}", "Claude"), ($"mcp:{copilot}", "Microsoft Copilot")],
            names.Select(n => ((string)n!["client"]!, (string)n["name"]!)).OrderBy(n => n.Item2, StringComparer.Ordinal));
        var who = (string)rows[0]!["actor"]!["id"]!;
        var people = JsonNode.Parse(await app.GetStringAsync($"/api/users?id={who}", TestContext.Current.CancellationToken))!;
        Assert.Equal("Kim", (string?)people["items"]![0]!["name"]);
    }

    [Fact]
    public async Task OnlyAdminsReadTheHistory()
    {
        await using var host = WorkbookHost.Start();
        using var admin = host.As("admin");
        using var worker = host.As("worker,it");
        foreach (var path in new[] { "/api/history", "/api/users?id=dev", "/api/assistants" })
        {
            using var read = await admin.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.True(read.IsSuccessStatusCode, $"{path}: {(int)read.StatusCode}");
            using var refused = await worker.GetAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }
    }

    [Fact]
    public void TwoAssistantsWithOneClientIdDoNotStart()
    {
        using var host = WorkbookHost.Start(("Workbook:Mcp:Clients:Claude", ClientId), ("Workbook:Mcp:Clients:Copilot", ClientId));
        var refused = Assert.Throws<InvalidOperationException>(() => host.CreateClient());
        Assert.Contains("Claude and Copilot", refused.Message, StringComparison.Ordinal);
    }

    // the checklist's rows once the change log has reached the event
    private static async Task<JsonArray> History(HttpClient http, string checklist, string until)
    {
        for (var tries = 0; ; tries++)
        {
            var rows = JsonNode.Parse(await http.GetStringAsync($"/api/history?target={checklist}", TestContext.Current.CancellationToken))!["items"]!.AsArray();
            if (rows.Any(r => (string?)r!["event"] == until))
                return rows;
            Assert.True(tries < 100, $"no {until} in {rows.ToJsonString()}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    // the one application of an event's rows
    private static string? Client(JsonArray rows, string alias) =>
        Assert.Single(rows.Where(r => (string?)r!["event"] == alias).Select(r => (string?)r!["client"]).Distinct());

    // Production with Entra ID; its signing keys are the test's instead of the directory's
    private static WebApplicationFactory<Program> EntraHost(RSA key, params (string Key, string Value)[] settings) =>
        WorkbookHost.Start([("Workbook:Mcp:Enabled", "true"), ("Workbook:Mcp:Url", Address), ("Workbook:InMemory", "true"),
                ("Workbook:EntraId:TenantId", Directory), ("Workbook:EntraId:ClientId", ClientId), .. settings])
            .WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Production");
                b.ConfigureTestServices(s => s.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
                {
                    var configuration = new OpenIdConnectConfiguration { Issuer = $"https://login.microsoftonline.com/{Directory}/v2.0" };
                    configuration.SigningKeys.Add(new RsaSecurityKey(key));
                    o.ConfigurationManager = new Microsoft.IdentityModel.Protocols.StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                }));
            });

    /// <summary>What the app reads before anyone signed in (W-42).</summary>
    [Fact]
    public async Task TheAppLearnsHowToSignIn()
    {
        using var key = RSA.Create(2048);
        await using var host = EntraHost(key);
        using var http = host.CreateClient();
        var entra = JsonNode.Parse(await http.GetStringAsync("/api/sign-in", TestContext.Current.CancellationToken))!["entraId"]!;
        Assert.Equal((Directory, ClientId, $"api://{ClientId}/access_as_user"), ((string)entra["tenantId"]!, (string)entra["clientId"]!, (string)entra["apiScope"]!));
        using var refused = await http.GetAsync("/api/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        // the test site as it is: nobody signs in, the app calls as before
        await using var site = WorkbookHost.Start();
        using var app = site.CreateClient();
        Assert.Equal("""{"entraId":null}""", await app.GetStringAsync("/api/sign-in", TestContext.Current.CancellationToken));
    }

    // the shape of an Entra ID v2.0 access token of a signed-in person
    private static string Token(RSA key, string role, string audience, string? client = null) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = $"https://login.microsoftonline.com/{Directory}/v2.0",
        Audience = audience,
        Expires = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(5),
        Claims = new Dictionary<string, object>
        {
            ["tid"] = Directory,
            ["oid"] = "00000000-0000-4000-8000-0000000000aa",
            ["sub"] = "pairwise",
            ["name"] = "Kim",
            ["scp"] = "access_as_user",
            ["ver"] = "2.0",
            ["roles"] = new[] { role },
            ["azp"] = client ?? audience,
        },
        SigningCredentials = new SigningCredentials(new RsaSecurityKey(key), SecurityAlgorithms.RsaSha256),
    });

    private static StringContent JsonContent(string json) => new(json, Encoding.UTF8, "application/json");
}
