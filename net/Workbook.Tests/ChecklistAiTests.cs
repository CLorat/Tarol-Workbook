using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>
/// Writing a checklist with an AI: the settings, the request sent to an OpenAI-compatible endpoint (Azure AI Foundry), the
/// parser's mistakes going back once, and failures named without the key. Against a fake handler, never a real service.
/// </summary>
public sealed class ChecklistAiTests
{
    private sealed class FakeAi(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode, string)> queue = new(answers);
        public List<(HttpRequestMessage Request, JsonNode Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request, JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!));
            var (status, body) = queue.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static string Reply(string content) =>
        new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }) }
            .ToJsonString();

    private static readonly AiSettings Azure = new(new Uri("https://warehouse.openai.azure.com"), "gpt-checklists", "secret-key");

    private static (ChecklistAi Ai, FakeAi Fake) Ai(AiSettings settings, params (HttpStatusCode, string)[] answers)
    {
        var fake = new FakeAi(answers);
        return (new ChecklistAi(new HttpClient(fake), settings), fake);
    }

    [Fact]
    public void SettingsNeedAllThreeAndAnHttpsEndpoint()
    {
        static IConfiguration Config(params (string, string)[] values) =>
            new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>($"Workbook:Ai:{v.Item1}", v.Item2))).Build();

        Assert.Null(AiSettings.From(Config(("Endpoint", "https://a.openai.azure.com"), ("Model", "m"))));
        Assert.Equal(Azure with { Key = "k" }, AiSettings.From(Config(("Endpoint", "https://warehouse.openai.azure.com"), ("Model", "gpt-checklists"), ("Key", "k"))));
        Assert.Throws<InvalidOperationException>(() => AiSettings.From(Config(("Endpoint", "http://a.example.com"), ("Model", "m"), ("Key", "k"))));
        Assert.DoesNotContain("secret-key", Azure.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://warehouse.openai.azure.com", "https://warehouse.openai.azure.com/openai/v1/chat/completions", true)]
    [InlineData("https://warehouse.services.ai.azure.com/", "https://warehouse.services.ai.azure.com/openai/v1/chat/completions", true)]
    [InlineData("https://warehouse.openai.azure.com/openai/v1", "https://warehouse.openai.azure.com/openai/v1/chat/completions", true)]
    [InlineData("https://api.example.com/v1", "https://api.example.com/v1/chat/completions", false)]
    [InlineData("https://llm.example.com/chat/completions?api-version=1", "https://llm.example.com/chat/completions?api-version=1", false)]
    public void FindsTheChatCompletionsAddress(string endpoint, string completions, bool azureKey)
    {
        var settings = new AiSettings(new Uri(endpoint), "m", "k");

        Assert.Equal(completions, settings.CompletionsUri.ToString());
        Assert.Equal(azureKey, settings.AzureKey);
    }

    [Fact]
    public async Task SendsTheDescriptionAndTheRequestAndTakesTheText()
    {
        var (ai, fake) = Ai(Azure, (HttpStatusCode.OK, Reply("Here you are:\n```checklist\n# Arrival\nSeal intact: yes / no, expect yes\n```")));

        var result = await ai.Draft(new DraftRequest("Check the seal of each truck", null), TestContext.Current.CancellationToken);

        Assert.Equal(new DraftResult("# Arrival\nSeal intact: yes / no, expect yes\n", [], 1), result with { Diagnostics = [] });
        Assert.Empty(result.Diagnostics);
        var (request, body) = Assert.Single(fake.Requests);
        Assert.Equal("https://warehouse.openai.azure.com/openai/v1/chat/completions", request.RequestUri!.ToString());
        Assert.Equal("secret-key", request.Headers.GetValues("api-key").Single());
        Assert.Null(request.Headers.Authorization);
        Assert.Equal("gpt-checklists", body["model"]!.GetValue<string>());
        var messages = body["messages"]!.AsArray();
        Assert.Equal(("system", "user"), (messages[0]!["role"]!.GetValue<string>(), messages[1]!["role"]!.GetValue<string>()));
        Assert.Contains("For each: questions asked once per pallet", messages[0]!["content"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Check the seal of each truck", messages[1]!["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task SendsTheCurrentTextToChangeItAndABearerKeyElsewhere()
    {
        var (ai, fake) = Ai(new AiSettings(new Uri("https://api.example.com/v1"), "m", "k2"), (HttpStatusCode.OK, Reply("Plate: text\nSeal: yes / no")));

        await ai.Draft(new DraftRequest("add a seal question", "Plate: text\n"), TestContext.Current.CancellationToken);

        var (request, body) = Assert.Single(fake.Requests);
        Assert.Equal(("Bearer", "k2"), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
        Assert.False(request.Headers.Contains("api-key"));
        Assert.Equal("Change this checklist as follows: add a seal question\n\n```checklist\nPlate: text\n```",
            body["messages"]![1]!["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task SendsTheParsersMistakesBackOnce()
    {
        var (ai, fake) = Ai(Azure,
            (HttpStatusCode.OK, Reply("```checklist\nTemperature: numbr\n```")),
            (HttpStatusCode.OK, Reply("```checklist\nTemperature: number °C\n```")));

        var result = await ai.Draft(new DraftRequest("temperature", null), TestContext.Current.CancellationToken);

        Assert.Equal(("Temperature: number °C\n", 2), (result.Source, result.Attempts));
        Assert.Empty(result.Diagnostics);
        var second = fake.Requests[1].Body["messages"]!.AsArray();
        Assert.Equal(4, second.Count);
        Assert.Equal("```checklist\nTemperature: numbr\n```", second[2]!["content"]!.GetValue<string>());
        Assert.StartsWith("The checklist parser found these mistakes:\nLine 1: \"numbr\" is no kind of answer", second[3]!["content"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GivesTheTextWithItsMistakesAfterTheSecondTry()
    {
        var (ai, fake) = Ai(Azure, (HttpStatusCode.OK, Reply("Temperature: numbr")), (HttpStatusCode.OK, Reply("Temperature: nmbr")));

        var result = await ai.Draft(new DraftRequest("temperature", null), TestContext.Current.CancellationToken);

        Assert.Equal(("Temperature: nmbr\n", 2), (result.Source, result.Attempts));
        Assert.Single(result.Diagnostics);
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task AnAnswerWithDashesIsSentBackAsAMistake()
    {
        var (ai, fake) = Ai(Azure, (HttpStatusCode.OK, Reply("- Seal intact {yes/no}")), (HttpStatusCode.OK, Reply("Seal intact: yes / no")));

        var result = await ai.Draft(new DraftRequest("seal", null), TestContext.Current.CancellationToken);

        Assert.Equal(("Seal intact: yes / no\n", 2), (result.Source, result.Attempts));
        Assert.Contains("without a dash in front", fake.Requests[1].Body["messages"]!.AsArray()[3]!["content"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"error\":\"bad key\"}", "answered 401 Unauthorized: {\"error\":\"bad key\"}")]
    [InlineData(HttpStatusCode.OK, "{\"choices\":[]}", "without a text")]
    [InlineData(HttpStatusCode.OK, "not json", "without a text")]
    public async Task NamesAFailureWithoutTheKey(HttpStatusCode status, string body, string message)
    {
        var (ai, _) = Ai(Azure, (status, body));

        var error = await Assert.ThrowsAsync<AiException>(() => ai.Draft(new DraftRequest("x", null), TestContext.Current.CancellationToken));

        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-key", error.Message, StringComparison.Ordinal);
    }
}
