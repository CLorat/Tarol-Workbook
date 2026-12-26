using System.Text.Json.Serialization;
using Tarol.Changes.AspNetCore;
using Tarol.Kernel;
using Tarol.Options;
using Tarol.Queries;
using Tarol.StronglyTypedId;
using Workbook.Language;

namespace Workbook.Hosting;

/// <summary>
/// <c>GET /api/runs/{run}/elsewhere?item&amp;value</c>: the other runs that gave a <c>unique across runs</c> answer, while the worker
/// types it (<see cref="RunsElsewhere"/>). A hand-written endpoint, as it reads a read model inside a run's view; a list can't
/// filter by an answer inside a run (W-30).
/// </summary>
public static class RunsElsewhereEndpoint
{
    /// <summary>The route: <c>?item=pallet.1.sscc&amp;value=…</c>.</summary>
    public const string Route = "/api/runs/{run:guid}/elsewhere";

    /// <summary>Maps the endpoint: the run must be readable by the caller (its own Read&lt;Run&gt;).</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoint.</returns>
    public static IEndpointConventionBuilder MapRunsElsewhere(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Route, async (HttpContext http, Guid run, string item, string value) =>
            {
                var tarol = ChangeEndpoints.Of(http);
                if (await tarol.Load(http, (Id<Run>)run) is not { } loaded)
                    return;                                          // the refusal or 404 is written
                var details = RunDetails.From(loaded);
                var (context, _, refused) = tarol.Edge(http);
                if (refused is not null)
                    return;
                var store = http.RequestServices.GetRequiredService<IReadModels>().Store<RunsRow>();
                var others = await RunsElsewhere.Find(store, RunsElsewhere.TenantOf(context.Tenant), run, details.Checklist.Value, ChecklistDefinition.FromJson(details.Definition),
                    item, value, details.Test, http.RequestAborted);
                http.Response.Headers.CacheControl = "no-store";
                await http.Response.WriteAsJsonAsync(others, ElsewhereJson.Default.IReadOnlyListOtherRun, cancellationToken: http.RequestAborted);
            })
            // read by the phone with fetch, not by the typed client (tarol-codegen takes Tarol's own entries only)
            .ExcludeFromDescription();
}

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(IReadOnlyList<OtherRun>))]
internal sealed partial class ElsewhereJson : JsonSerializerContext;
