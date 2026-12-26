using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>People's names and IT's settings on PostgreSQL (W-47): they outlive the host, and the password and the address are not readable in the database.</summary>
public sealed class PeopleStorageTests : IAsyncLifetime
{
    private const string Password = "the mail server's password";

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder(TestImages.Postgres).Build();

    public async ValueTask InitializeAsync()
    {
        TestImages.UseMirror();
        await database.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task NamesAndSettingsOutliveTheHostAndNothingSecretIsReadable()
    {
        await using (var host = Host())
        {
            using var client = host.As("it");
            using var me = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/me", UriKind.Relative));
            foreach (var (name, value) in new[] { ("X-Dev-User", "kim"), ("X-Dev-Name", "Kim Berger"), ("X-Dev-Email", "kim@example.com") })
                me.Headers.Add(name, value);
            using var seen = await client.SendAsync(me, TestContext.Current.CancellationToken);
            Assert.True(seen.IsSuccessStatusCode);
            var values = new JsonObject
            {
                ["Tarol:Mail:Host"] = "mail.example.com",
                ["Tarol:Mail:From"] = "workbook@example.com",
                ["Tarol:Mail:User"] = "workbook",
                ["Tarol:Mail:Password"] = Password,
                ["Tarol:Users:ForgetAfterDays"] = "90",
            };
            using var content = new StringContent(new JsonObject { ["values"] = values }.ToJsonString(), Encoding.UTF8, "application/json");
            using var saved = await client.PutAsync(new Uri("/api/admin/settings", UriKind.Relative), content, TestContext.Current.CancellationToken);
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        await using var next = Host();
        using var it = next.As("it");
        var kim = Assert.Single((await Read(it, "/api/users?id=kim"))["items"]!.AsArray())!;
        Assert.Equal("Kim Berger", (string?)kim["name"]);
        Assert.Equal("kim@example.com", (string?)kim["email"]);
        var settings = (await Read(it, "/api/admin/settings")).AsArray().ToDictionary(s => (string)s!["key"]!, s => s!);
        Assert.Equal("90", (string?)settings["Tarol:Users:ForgetAfterDays"]["value"]);
        Assert.Equal("mail.example.com", (string?)settings["Tarol:Mail:Host"]["value"]);
        Assert.True((bool)settings["Tarol:Mail:Password"]["isSet"]!);
        Assert.Null(settings["Tarol:Mail:Password"]["value"]);

        var dump = await database.ExecAsync(["pg_dump", "-U", PostgreSqlBuilder.DefaultUsername, "--inserts", PostgreSqlBuilder.DefaultDatabase], TestContext.Current.CancellationToken);
        Assert.Equal(0, dump.ExitCode);
        Assert.Contains("mail.example.com", dump.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, dump.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("kim@example.com", dump.Stdout, StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> Host() => WorkbookHost.Start(
        ("ConnectionStrings:Workbook", database.GetConnectionString()),
        (WorkbookFiles.MasterKey, Convert.ToBase64String(new byte[32])),
        ("Tarol:Files:Links:Keys:0", new string('k', 48)));

    private static async Task<JsonNode> Read(HttpClient client, string path)
    {
        using var answer = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        var text = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{path}: {(int)answer.StatusCode} {text}");
        return JsonNode.Parse(text)!;
    }
}
