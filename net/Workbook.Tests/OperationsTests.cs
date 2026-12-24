using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Tarol.Changes;
using Tarol.Kernel;
using Tarol.Options;
using Tarol.Results;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>
/// The operations' own decisions (Workbook.Operations.cs, W-30): what they answer for a request Tarol has bound and checked.
/// Binding, grants and the HTTP answers are Tarol's; the answers before and after the move are compared in the PR.
/// </summary>
public sealed class OperationsTests
{
    private static readonly ChangeContext Context = new(OperationContext.Start(Actor.User("ada"), Option.None, TimeProvider.System), DateTimeOffset.UnixEpoch, new Reads(new Dictionary<string, object>()));
    private static readonly AiSettings Settings = new(new Uri("https://warehouse.openai.azure.com"), "m", "k");

    private sealed class FakeAi(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string Reply(string content) =>
        new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }) }
            .ToJsonString();

    private static T Valid<T>(Result<T> result)
        where T : notnull
    {
        Assert.True(result.TryGetValue(out T? value), $"expected a value, got {result}");
        return value;
    }

    private static DraftChecklist Ask(string request) => new(Valid(AiRequest.Create(request)), Option.None);

    private static Violation Refused<T>(Result<T> result)
        where T : notnull
    {
        Assert.True(result.TryGetValue(out Violation? violation), $"expected a refusal, got {result}");
        return violation;
    }

    [Fact]
    public async Task ThePreviewReadsAsPublishingReads()
    {
        var result = await new PreviewChecklistOperation().Run(new PreviewChecklist(Valid(ChecklistSource.Create("# A\nSeal intact: yes / no\n"))), Context,
            TestContext.Current.CancellationToken);
        Assert.True(result.TryGetValue(out ParseResult? parsed));
        Assert.Equal(1, parsed.ItemCount);
        Assert.Empty(parsed.Diagnostics);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLanguageSaysWhetherThereIsAnAi(bool configured)
    {
        using var http = new HttpClient(new FakeAi(HttpStatusCode.OK, "{}"));
        var result = await new DescribeChecklistLanguageOperation(configured ? new ChecklistAi(http, Settings) : null)
            .Run(new DescribeChecklistLanguage(), Context, TestContext.Current.CancellationToken);
        Assert.True(result.TryGetValue(out LanguageInfo? info));
        Assert.Equal(configured, info.Ai);
        Assert.Equal(ChecklistLanguage.Prompt, info.Prompt);
    }

    [Fact]
    public async Task ARequestOfSpacesIsRefusedBeforeTheAiIsAsked()
    {
        var fake = new FakeAi(HttpStatusCode.OK, Reply("Plate: text"));
        using var http = new HttpClient(fake);
        var violation = Refused(await new DraftChecklistOperation(NullLogger<DraftChecklistOperation>.Instance, new ChecklistAi(http, Settings))
            .Run(Ask("   "), Context, TestContext.Current.CancellationToken));
        var field = Assert.Single(Assert.IsType<Invalid>(violation).Errors);
        Assert.Equal(("request", WorkbookErrors.RequestEmpty), (field.Field, field.Code));
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public async Task WithoutAnAiTheDraftIsUnavailable()
    {
        var violation = Refused(await new DraftChecklistOperation(NullLogger<DraftChecklistOperation>.Instance, null)
            .Run(Ask("Inbound with seal"), Context, TestContext.Current.CancellationToken));
        var error = Assert.IsType<Error>(violation);
        Assert.Equal((WorkbookErrors.AiUnavailable, ErrorType.Unavailable), (error.Code, error.Type));
    }

    [Fact]
    public async Task AFailingAiIsUnavailableAndNamedWithoutTheKey()
    {
        using var http = new HttpClient(new FakeAi(HttpStatusCode.Unauthorized, """{"error":"refused"}"""));
        var violation = Refused(await new DraftChecklistOperation(NullLogger<DraftChecklistOperation>.Instance, new ChecklistAi(http, Settings))
            .Run(Ask("Inbound with seal"), Context, TestContext.Current.CancellationToken));
        var error = Assert.IsType<Error>(violation);
        Assert.Equal((WorkbookErrors.AiUnavailable, ErrorType.Unavailable), (error.Code, error.Type));
        Assert.Contains("401", error.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(Settings.Key, error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAiDraftLandsAsTheParserReadsIt()
    {
        using var http = new HttpClient(new FakeAi(HttpStatusCode.OK, Reply("```checklist\n# A\nPlate: text\n```")));
        var result = await new DraftChecklistOperation(NullLogger<DraftChecklistOperation>.Instance, new ChecklistAi(http, Settings))
            .Run(Ask("Inbound with plate"), Context, TestContext.Current.CancellationToken);
        Assert.True(result.TryGetValue(out DraftResult? draft));
        Assert.Equal((1, 0), (draft.Attempts, draft.Diagnostics.Count));
    }
}
