using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Workbook.Language;

namespace Workbook.Hosting;

/// <summary>
/// Where the AI that writes checklists is: an OpenAI-compatible chat completions endpoint, such as a deployment in Azure AI
/// Foundry. From <c>Workbook:Ai:Endpoint</c>, <c>Workbook:Ai:Model</c> and <c>Workbook:Ai:Key</c> (a secret: an environment
/// variable or a secret store, never a file in git); without all three there is no AI drafting.
/// </summary>
/// <param name="Endpoint">The chat completions address (<see cref="CompletionsUri"/>).</param>
/// <param name="Model">The model or the deployment's name.</param>
/// <param name="Key">The key.</param>
public sealed record AiSettings(Uri Endpoint, string Model, string Key)
{
    /// <summary>The configuration section.</summary>
    public const string Section = "Workbook:Ai";

    /// <summary>The settings, or <see langword="null"/> when one of them is missing.</summary>
    /// <param name="configuration">The host's configuration.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidOperationException">The endpoint is set but no https address.</exception>
    public static AiSettings? From(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        if (section["Endpoint"] is not { Length: > 0 } endpoint || section["Model"] is not { Length: > 0 } model
            || section["Key"] is not { Length: > 0 } key)
            return null;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback))
            throw new InvalidOperationException($"{Section}:Endpoint must be an https address, e.g. https://my-resource.openai.azure.com.");
        return new AiSettings(uri, model, key);
    }

    /// <summary>
    /// The chat completions address: the endpoint as it is when it ends in <c>/chat/completions</c>; with
    /// <c>/chat/completions</c> added when it ends in <c>/v1</c> (<c>https://api.example.com/v1</c>); else with
    /// <c>/openai/v1/chat/completions</c> added, Azure's OpenAI v1 API (<c>https://my-resource.openai.azure.com</c>,
    /// <c>https://my-resource.services.ai.azure.com</c>).
    /// </summary>
    public Uri CompletionsUri
    {
        get
        {
            var text = Endpoint.GetLeftPart(UriPartial.Path).TrimEnd('/');
            if (text.EndsWith("/chat/completions", StringComparison.Ordinal))
                return Endpoint;
            return new Uri(text + (text.EndsWith("/v1", StringComparison.Ordinal) ? "/chat/completions" : "/openai/v1/chat/completions") + Endpoint.Query);
        }
    }

    /// <summary>Whether the key goes in Azure's <c>api-key</c> header (a host under azure.com) rather than <c>Authorization: Bearer</c>.</summary>
    public bool AzureKey => Endpoint.Host.EndsWith(".azure.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Leaves the key out, so that the settings can be logged.</summary>
    /// <returns>The endpoint and the model.</returns>
    public override string ToString() => $"{Endpoint} ({Model})";
}

/// <summary>What the editor asks the AI: a description of the checklist, and the current text when it is to be changed.</summary>
/// <param name="Request">What the checklist is for, in the admin's words, or what to change.</param>
/// <param name="Source">The editor's text, to change; <see langword="null"/> or empty for a new checklist.</param>
public sealed record DraftRequest(string Request, string? Source);

/// <summary>What the AI wrote, as the parser read it.</summary>
/// <param name="Source">The checklist's text, for the editor.</param>
/// <param name="Diagnostics">The mistakes the parser still finds (none, mostly).</param>
/// <param name="Attempts">How many times the AI was asked: 1, or 2 when its first text had mistakes.</param>
public sealed record DraftResult(string Source, IReadOnlyList<Diagnostic> Diagnostics, int Attempts);

/// <summary>The AI service failed or answered nothing usable.</summary>
/// <param name="message">What happened, without the key.</param>
public sealed class AiException(string message) : Exception(message);

/// <summary>
/// Has the AI write a checklist (<see cref="AiSettings"/>): the language's description (<see cref="ChecklistLanguage"/>) and the
/// admin's request go to the chat completions endpoint, the parser reads the answer, and when it finds mistakes they go back to
/// the AI once. The text lands in the editor, unsaved: the admin reads it before saving or publishing.
/// </summary>
/// <param name="http">The client.</param>
/// <param name="settings">Where the AI is.</param>
public sealed class ChecklistAi(HttpClient http, AiSettings settings)
{
    /// <summary>The longest request taken.</summary>
    public const int MaxRequestLength = 4000;

    /// <summary>Writes a checklist.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The text and its mistakes.</returns>
    /// <exception cref="AiException">The AI service failed.</exception>
    public async Task<DraftResult> Draft(DraftRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ask = request.Source is { Length: > 0 } source && source.Trim().Length > 0
            ? $"Change this checklist as follows: {request.Request}\n\n```checklist\n{source.TrimEnd()}\n```"
            : request.Request;
        List<ChatMessage> messages = [new("system", ChecklistLanguage.Instructions), new("user", ask)];

        var (text, result) = await Ask(messages, cancellationToken);
        if (result.Diagnostics.Count == 0)
            return new DraftResult(text, [], 1);

        messages.Add(new("assistant", $"```checklist\n{text}```"));
        messages.Add(new("user", "The checklist parser found these mistakes:\n"
            + string.Join('\n', result.Diagnostics.Select(d => $"Line {d.Line}: {d.Message}"))
            + "\nWrite the whole checklist again without them, in one ```checklist code block."));
        (text, result) = await Ask(messages, cancellationToken);
        return new DraftResult(text, result.Diagnostics, 2);
    }

    private async Task<(string Text, ParseResult Result)> Ask(List<ChatMessage> messages, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, settings.CompletionsUri)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new ChatRequest(settings.Model, messages), AiJson.Default.ChatRequest), Encoding.UTF8, "application/json"),
        };
        if (settings.AzureKey)
            message.Headers.Add("api-key", settings.Key);
        else
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.Key);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException error)
        {
            throw new AiException($"The AI service at {settings.CompletionsUri.Host} is not reachable: {error.Message}");
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new AiException($"The AI service answered {(int)response.StatusCode} {response.ReasonPhrase}: "
                    + Shorten(await response.Content.ReadAsStringAsync(cancellationToken)));
            ChatResponse? chat;
            try
            {
                chat = await response.Content.ReadFromJsonAsync(AiJson.Default.ChatResponse, cancellationToken);
            }
            catch (JsonException)
            {
                chat = null;
            }
            if (chat?.Choices is not [{ Message.Content: { Length: > 0 } content }, ..])
                throw new AiException("The AI service answered without a text.");

            var text = ChecklistLanguage.Extract(content);
            var result = ChecklistParser.Parse(text);
            // an answer in the first format: take its conversion
            if (result.Converted is { } converted)
                (text, result) = (converted, ChecklistParser.Parse(converted));
            return (text, result);
        }
    }

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
}

/// <summary>The editor's AI endpoints: the language's description and prompt, and writing a checklist.</summary>
public static class ChecklistAiEndpoints
{
    /// <summary>The description, the prompt and whether an AI is configured.</summary>
    public const string LanguagePath = "/api/checklist-language";

    /// <summary>Writing a checklist with the AI.</summary>
    public const string DraftPath = "/api/checklist-draft";

    /// <summary>Registers the AI client when <see cref="AiSettings"/> are complete.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="configuration">The host's configuration.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddChecklistAi(this IServiceCollection services, IConfiguration configuration)
    {
        if (AiSettings.From(configuration) is { } settings)
        {
            services.AddSingleton(settings);
            services.AddHttpClient<ChecklistAi>(c => c.Timeout = TimeSpan.FromMinutes(2));
        }
        return services;
    }

    /// <summary>Maps the endpoints, for admins only.</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoints.</returns>
    public static IEndpointRouteBuilder MapChecklistAi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(LanguagePath, (IServiceProvider services) =>
                Results.Json(new LanguageInfo(ChecklistLanguage.Description, ChecklistLanguage.Prompt, services.GetService<AiSettings>() is not null),
                    HostJson.Default.LanguageInfo))
            .RequireAuthorization(p => p.RequireRole("admin"))
            .ExcludeFromDescription();
        endpoints.MapPost(DraftPath, async (DraftRequest request, IServiceProvider services, CancellationToken cancellationToken) =>
            {
                if (services.GetService<ChecklistAi>() is not { } ai)
                    return Results.Problem("No AI is configured: the server needs Workbook:Ai:Endpoint, Model and Key.", statusCode: StatusCodes.Status503ServiceUnavailable);
                if (request.Request.Trim().Length == 0 || request.Request.Length > ChecklistAi.MaxRequestLength)
                    return Results.Problem($"Describe the checklist in 1 to {ChecklistAi.MaxRequestLength} characters.", statusCode: StatusCodes.Status400BadRequest);
                if (request.Source?.Length > ChecklistPreview.MaxLength)
                    return Results.Problem($"A checklist has at most {ChecklistPreview.MaxLength} characters.", statusCode: StatusCodes.Status400BadRequest);
                try
                {
                    return Results.Json(await ai.Draft(request, cancellationToken), HostJson.Default.DraftResult);
                }
                catch (AiException error)
                {
                    return Results.Problem(error.Message, statusCode: StatusCodes.Status502BadGateway);
                }
            })
            .RequireAuthorization(p => p.RequireRole("admin"))
            .ExcludeFromDescription();
        return endpoints;
    }
}

/// <summary>The language's description for the editor.</summary>
/// <param name="Description">The description (Markdown).</param>
/// <param name="Prompt">What Copy for a chat AI copies.</param>
/// <param name="Ai">Whether Write with AI is available.</param>
public sealed record LanguageInfo(string Description, string Prompt, bool Ai);

internal sealed record ChatMessage(string Role, string Content);

internal sealed record ChatRequest(string Model, IReadOnlyList<ChatMessage> Messages);

internal sealed record ChatResponse(IReadOnlyList<ChatChoice>? Choices);

internal sealed record ChatChoice(ChatMessage? Message);

/// <summary>The chat completions JSON: no reflection.</summary>
[JsonSerializable(typeof(ChatRequest))]
[JsonSerializable(typeof(ChatResponse))]
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
internal sealed partial class AiJson : JsonSerializerContext;
