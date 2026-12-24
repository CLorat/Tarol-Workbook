using System.Text.Json.Serialization;
using Workbook.Language;

namespace Workbook.Hosting;

/// <summary>What the editor sends to have a checklist's text read: the text.</summary>
/// <param name="Source">The checklist's text.</param>
public sealed record PreviewRequest(string Source);

/// <summary>
/// The editor's live preview: <c>POST /api/checklist-preview</c> reads a checklist's text with the parser that publishing uses
/// (<see cref="ChecklistParser"/>) and answers the definition and the mistakes by line, without storing anything. For admins
/// only, as the checklists they write.
/// </summary>
public static class ChecklistPreview
{
    /// <summary>The route.</summary>
    public const string Path = "/api/checklist-preview";

    /// <summary>The longest text read, as the model's checklist text.</summary>
    public const int MaxLength = 100_000;

    /// <summary>Maps the preview.</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoint.</returns>
    public static IEndpointConventionBuilder MapChecklistPreview(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost(Path, (PreviewRequest request) =>
                request.Source.Length > MaxLength
                    ? Results.Problem($"A checklist has at most {MaxLength} characters.", statusCode: StatusCodes.Status400BadRequest)
                    : Results.Json(ChecklistParser.Parse(request.Source), ChecklistJson.Default.ParseResult))
            .RequireAuthorization(p => p.RequireRole("admin"))
            // not in the OpenAPI document: tarol-codegen takes Tarol's own entries only; the app reads it untyped
            .ExcludeFromDescription();
}

/// <summary>The host's own JSON: no reflection.</summary>
[JsonSerializable(typeof(PreviewRequest))]
[JsonSerializable(typeof(DraftRequest))]
[JsonSerializable(typeof(DraftResult))]
[JsonSerializable(typeof(LanguageInfo))]
[JsonSerializable(typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))]
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
public sealed partial class HostJson : JsonSerializerContext;

/// <summary>The host's request limits.</summary>
public static class WorkbookLimits
{
    /// <summary>
    /// The largest body a change reads, in bytes: a checklist of <see cref="ChecklistPreview.MaxLength"/> characters at 6 bytes
    /// each, the most JSON takes for one (<c>\u0001</c>), and room for the rest of the request.
    /// </summary>
    public const int MaxBody = 1024 * 1024;
}
