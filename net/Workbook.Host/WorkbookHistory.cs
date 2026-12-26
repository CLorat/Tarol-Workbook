using System.Security.Claims;
using System.Text.Json.Serialization;
using Tarol.Audit;
using Tarol.Audit.Npgsql;
using Tarol.Changes.AspNetCore;
using Tarol.Persistence;

namespace Workbook.Hosting;

/// <summary>An assistant as the history names it.</summary>
/// <param name="Client">What the store records for a change made through it (<see cref="WorkbookHistory.ClientOf"/>).</param>
/// <param name="Name">Its name, e.g. <c>Claude</c>.</param>
public sealed record AssistantName(string Client, string Name);

/// <summary>
/// The history of a checklist (W-47): who changed it, when, and whether through an AI assistant. Tarol.Audit's change log of the
/// aggregate Checklist and the users directory for the names, for admins. A run has its audit trail instead (<c>Run.trail</c>, W-19).
/// </summary>
public static class WorkbookHistory
{
    /// <summary>The change log's route.</summary>
    public const string Path = "/api/history";

    /// <summary>The names of the people in it.</summary>
    public const string UsersPath = "/api/users";

    /// <summary>The names of the assistants in it.</summary>
    public const string AssistantsPath = "/api/assistants";

    /// <summary>The assistants' names with their client ids: <c>Workbook:Mcp:Clients:Claude = &lt;client id&gt;</c>.</summary>
    public const string ClientsSection = "Workbook:Mcp:Clients";

    /// <summary>What the store records for a change through <c>/mcp</c>; the client id follows after a colon when the token names one.</summary>
    public const string Assistant = "mcp";

    private const string Policy = "history";

    /// <summary>Registers the change log and the users directory, beside the store.</summary>
    /// <param name="tarol">The host's Tarol, after the store.</param>
    /// <returns>The builder.</returns>
    public static TarolBuilder AddWorkbookHistory(this TarolBuilder tarol)
    {
        ArgumentNullException.ThrowIfNull(tarol);
        tarol.Services.AddAuthorizationBuilder().AddPolicy(Policy, p => p.RequireRole("admin"));
        tarol.AddAudit(a => a.Add<Checklist>()).AddUserNames();
        return tarol.UsesInMemoryStore ? tarol.UseInMemoryAudit() : tarol.UseNpgsqlAudit();
    }

    /// <summary>Maps the change log, the people's and the assistants' names, all for admins.</summary>
    /// <param name="app">The host.</param>
    /// <returns>The host.</returns>
    /// <exception cref="InvalidOperationException">Two assistants have one client id.</exception>
    public static WebApplication MapWorkbookHistory(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapAudit(Path, Policy);
        app.MapTarolUsers(UsersPath).RequireAuthorization(Policy);
        var names = Names(app.Configuration);
        // read by the history only, not by the typed client (tarol-codegen takes Tarol's own entries only)
        app.MapGet(AssistantsPath, () => Results.Json(names, HistoryJson.Default.IReadOnlyListAssistantName))
            .RequireAuthorization(Policy).ExcludeFromDescription();
        return app;
    }

    /// <summary>The caller as <c>/mcp</c> hands them to the entries of <c>/api</c>: the same person with the same roles, marked.</summary>
    /// <param name="caller">The caller.</param>
    /// <returns>The marked caller.</returns>
    public static ClaimsPrincipal ThroughAssistant(ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        // an identity's label is set in this process only: no token can bring it
        return new ClaimsPrincipal([.. caller.Identities, new ClaimsIdentity { Label = Assistant }]);
    }

    /// <summary>
    /// The application recorded with a change (Tarol's <c>ChangeEndpointOptions.Client</c>): the token's client id, and for a change
    /// through <c>/mcp</c> <see cref="Assistant"/> before it. So a change through an assistant is told apart from one in the app even
    /// while both use one app registration.
    /// </summary>
    /// <param name="caller">The caller.</param>
    /// <returns>It, or <see langword="null"/> when the token names no client and the call came to <c>/api</c>.</returns>
    public static string? ClientOf(ClaimsPrincipal caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var id = new[] { "client_id", "azp", "appid" }.Select(c => caller.FindFirst(c)?.Value).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        return caller.Identities.Any(i => i.Label == Assistant) ? Recorded(id) : id;
    }

    private static string Recorded(string? id) => id is null ? Assistant : $"{Assistant}:{id}";

    private static IReadOnlyList<AssistantName> Names(IConfiguration configuration)
    {
        var names = configuration.GetSection(ClientsSection).GetChildren()
            .Where(c => !string.IsNullOrWhiteSpace(c.Value)).Select(c => new AssistantName(Recorded(c.Value!.Trim()), c.Key)).ToList();
        if (names.GroupBy(n => n.Client).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new InvalidOperationException(
                $"{ClientsSection} gives {string.Join(" and ", twice.Select(n => n.Name))} one client id: the history couldn't tell them apart. Each needs an app registration of its own.");
        }
        return names;
    }
}

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(IReadOnlyList<AssistantName>))]
internal sealed partial class HistoryJson : JsonSerializerContext;
