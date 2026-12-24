using Tarol.Changes.AspNetCore;
using Tarol.Files;
using Tarol.Persistence;
using Tarol.StronglyTypedId;
using Workbook.Hosting.Pdf;

namespace Workbook.Hosting;

/// <summary>
/// <c>GET /api/runs/{run}/pdf</c>: a filled-in checklist as a PDF to download. Read as the run's view is (Tarol's
/// <c>ChangeEndpoints.Load</c>: the caller's tenant, the role map's <c>Read&lt;Run&gt;</c>, the ETag), then written by
/// <see cref="RunReport"/> (QuestPDF; its licence from <c>Workbook:QuestPdfLicense</c>); answers that were changed
/// are always in it, struck through with their reasons; with <c>?trail=true</c> it ends with the run's audit trail (decision W-19;
/// <c>?changes=true</c>, its earlier name, still works). Times are in <c>Workbook:TimeZone</c> (default Europe/Berlin, UTC where the zone is unknown).
/// </summary>
public static class RunPdf
{
    /// <summary>The route.</summary>
    public const string Route = "/api/runs/{run:guid}/pdf";

    /// <summary>The time zone when <c>Workbook:TimeZone</c> is not set.</summary>
    public const string DefaultTimeZone = "Europe/Berlin";

    /// <summary>The time zone of the reports.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The zone.</returns>
    public static TimeZoneInfo Zone(IConfiguration configuration)
    {
        var id = configuration["Workbook:TimeZone"] is { Length: > 0 } configured ? configured : DefaultTimeZone;
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
    }

    /// <summary>Maps the download.</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoint.</returns>
    public static IEndpointConventionBuilder MapRunPdf(this IEndpointRouteBuilder endpoints)
    {
        var configuration = endpoints.ServiceProvider.GetRequiredService<IConfiguration>();
        var zone = Zone(configuration);
        RunReport.Configure(configuration);
        return endpoints.MapGet(Route, async (HttpContext http, Guid run) =>
            {
                var tarol = ChangeEndpoints.Of(http);
                if (await tarol.Load(http, (Id<Run>)run) is not { } loaded)
                    return;                                          // the refusal, 404 or 304 is written
                var details = RunDetails.From(loaded);
                // ?trail=true: the audit trail at the end (GxP); ?changes=true is its earlier name, kept for links already given
                var trail = http.Request.Query["trail"] == "true" || http.Request.Query["changes"] == "true";
                var bytes = RunReport.Write(details, zone, await Photos(http, tarol, details), trail, await RunsElsewhere.Of(http, details));
                http.Response.ContentType = "application/pdf";
                http.Response.Headers.ContentDisposition = $"attachment; filename=\"{FileName(details, trail)}\"";
                await http.Response.Body.WriteAsync(bytes, http.RequestAborted);
            })
            // a download link, not in the OpenAPI document (tarol-codegen takes Tarol's own entries only)
            .ExcludeFromDescription();
    }

    // the run's photos, read and decrypted for the caller's tenant: reading the run was allowed, and its photos are part of it
    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<byte[]>>> Photos(HttpContext http, ChangeEndpoints tarol, RunDetails run)
    {
        var byKey = new Dictionary<string, IReadOnlyList<byte[]>>(StringComparer.Ordinal);
        if (run.Photos.Count == 0)
            return byKey;
        var (context, _, refused) = tarol.Edge(http);
        if (refused is not null)
            return byKey;
        var reader = http.RequestServices.GetRequiredService<IAggregateReader>();
        var files = http.RequestServices.GetRequiredService<IFileStore>();
        foreach (var group in run.Photos.GroupBy(p => p.Item.Value, StringComparer.Ordinal))
        {
            var photos = new List<byte[]>();
            foreach (var of in group)
            {
                // a photo gone since is left out
                if (!(await reader.Load(of.Photo, context, http.RequestAborted)).TryGetValue(out RunPhoto? photo) || photo.Photo is not { } file)
                    continue;
                if (!(await files.Open(context, file, http.RequestAborted)).TryGetValue(out Stream? content))
                    continue;
                await using (content)
                {
                    using var copy = new MemoryStream();
                    await content.CopyToAsync(copy, http.RequestAborted);
                    photos.Add(copy.ToArray());
                }
            }
            byKey[group.Key] = photos;
        }
        return byKey;
    }

    /// <summary>The download's file name: the reference and the checklist, in letters, digits and hyphens.</summary>
    /// <param name="run">The run.</param>
    /// <param name="trail">Whether it is the report with the audit trail (its name ends in <c>-with-audit-trail</c>).</param>
    /// <returns>The name, ending in .pdf.</returns>
    public static string FileName(RunDetails run, bool trail = false)
    {
        var name = Workbook.Language.ChecklistParser.KeyOf($"{run.Reference.Value} {run.Title.Value}");
        return (name.Length > 0 ? name : "checklist") + (trail ? "-with-audit-trail" : "") + ".pdf";
    }
}
