using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Workbook.Language;

namespace Workbook.Hosting.Mcp;

/// <summary>
/// The MCP tools (W-41): reading checklists and runs, and writing a new checklist as a draft. Each runs the entries of
/// <c>/api</c> as the caller (<see cref="TarolCalls"/>). None publishes, changes or retires a checklist, or touches a run.
/// </summary>
/// <param name="calls">Runs the entries.</param>
/// <param name="current">The request, for the links into the app without a configured address.</param>
/// <param name="configuration">The server's public address (<see cref="WorkbookMcp.UrlKey"/>).</param>
[McpServerToolType]
public sealed class WorkbookTools(TarolCalls calls, IHttpContextAccessor current, IConfiguration configuration)
{
    private const int PageSize = 50;

    // readable for the model: umlauts and quotes as they are; the text is JSON in a JSON-RPC answer, never HTML
    private static readonly JsonSerializerOptions Plain = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The checklists, a page at a time.</summary>
    /// <param name="state">Only this state.</param>
    /// <param name="customer">Only this customer.</param>
    /// <param name="after">The page after.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page.</returns>
    [McpServerTool(Name = "list_checklists", Title = "List checklists", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the checklists by title: id, title, customer, state, published version, number of questions. 50 per page; 'total' counts all that match.")]
    public async Task<CallToolResult> ListChecklists(
        [Description("Only checklists in this state: Draft, Published or Retired.")] string? state = null,
        [Description("Only checklists of this customer, exactly as written in the list.")] string? customer = null,
        [Description("The 'next' value of the page before, for the page after it.")] string? after = null,
        CancellationToken cancellationToken = default) =>
        Answer(await List(nameof(Checklists), new() { ["state"] = state, ["customer"] = customer, ["after"] = after }, cancellationToken));

    /// <summary>A checklist with its text.</summary>
    /// <param name="id">The checklist.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The checklist.</returns>
    [McpServerTool(Name = "get_checklist", Title = "Read a checklist", ReadOnly = true, OpenWorld = false)]
    [Description("Reads one checklist with its text in the checklist language ('draft': the text being edited, which may be newer than the published version).")]
    public async Task<CallToolResult> GetChecklist([Description("The checklist's id, from list_checklists.")] Guid id, CancellationToken cancellationToken = default)
    {
        var answer = await calls.Run(nameof(ChecklistDetails), new Dictionary<string, string> { ["checklist"] = id.ToString() }, cancellationToken: cancellationToken);
        if (answer is { Ok: true, Body: JsonObject checklist })
        {
            checklist.Remove("candidateDefinition");
            checklist.Remove("definition");       // the text once more, as the phone reads it
            checklist["link"] = Link($"checklists/{id}");
        }
        return Answer(answer);
    }

    /// <summary>The runs, a page at a time.</summary>
    /// <param name="state">Only this state.</param>
    /// <param name="customer">Only this customer.</param>
    /// <param name="checklist">Only of this checklist.</param>
    /// <param name="after">The page after.</param>
    /// <param name="test">Test runs in place of real ones.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page.</returns>
    [McpServerTool(Name = "list_runs", Title = "List filled-in checklists", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the runs (filled-in checklists), the newest first: id, checklist, reference of the delivery, who, when, state and number of deviations (answers outside what is expected). Test runs, which try out a new version of a checklist and are no record of a delivery, are left out unless asked for. 50 per page; 'total' counts all that match. The answers are in get_run.")]
    public async Task<CallToolResult> ListRuns(
        [Description("Only runs in this state: InProgress, Completed or Cancelled.")] string? state = null,
        [Description("Only runs for this customer, exactly as written in the list.")] string? customer = null,
        [Description("Only runs of the checklist with this id.")] Guid? checklist = null,
        [Description("The 'next' value of the page before, for the page after it.")] string? after = null,
        [Description("true lists the test runs instead of the real ones.")] bool test = false,
        CancellationToken cancellationToken = default)
    {
        var answer = await List(nameof(Runs), new() { ["state"] = state, ["customer"] = customer, ["checklist"] = checklist?.ToString(), ["test"] = test ? "true" : "false", ["after"] = after }, cancellationToken);
        if (answer is { Ok: true, Body: JsonObject page })
        {
            foreach (var row in page["items"]!.AsArray())
                row!.AsObject().Remove("answers");
        }
        return Answer(answer);
    }

    /// <summary>A run with its answers.</summary>
    /// <param name="id">The run.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run.</returns>
    [McpServerTool(Name = "get_run", Title = "Read a filled-in checklist", ReadOnly = true, OpenWorld = false)]
    [Description("Reads one run: who filled it in, for which delivery, and each answer with its question, note and whether it is a deviation. In an answer's 'item', a number is the instance of a repeated question (pallet.2.sscc is the second pallet's).")]
    public async Task<CallToolResult> GetRun([Description("The run's id, from list_runs.")] Guid id, CancellationToken cancellationToken = default)
    {
        var answer = await calls.Run(nameof(RunDetails), new Dictionary<string, string> { ["run"] = id.ToString() }, cancellationToken: cancellationToken);
        if (answer is { Ok: true, Body: JsonObject run })
        {
            var definition = ChecklistDefinition.FromJson((string?)run["definition"] ?? "");
            foreach (var given in run["answers"]!.AsArray().OfType<JsonObject>())
            {
                if (ChecklistAnswers.Resolve(definition, (string?)given["item"] ?? "") is { } item)
                    given["question"] = item.Label;
            }
            run["photoCount"] = run["photos"]!.AsArray().Count;
            foreach (var left in (string[])["definition", "trail", "photos"])
                run.Remove(left);
            run["link"] = Link($"runs/{id}");
        }
        return Answer(answer);
    }

    /// <summary>The checklist language.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Its description.</returns>
    [McpServerTool(Name = "checklist_language", Title = "How checklists are written", ReadOnly = true, OpenWorld = false)]
    [Description("Describes the language checklists are written in, with examples. Read it before create_checklist.")]
    public async Task<CallToolResult> Language(CancellationToken cancellationToken = default)
    {
        var answer = await calls.Run(nameof(DescribeChecklistLanguage), cancellationToken: cancellationToken);
        return answer.Ok ? Text(ChecklistLanguage.Description) : Answer(answer);
    }

    /// <summary>Creates a checklist as a draft with its text.</summary>
    /// <param name="title">The title.</param>
    /// <param name="text">The text.</param>
    /// <param name="customer">The customer.</param>
    /// <param name="description">What it is for.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new checklist's id and link, or the mistakes.</returns>
    [McpServerTool(Name = "create_checklist", Title = "Create a checklist", Destructive = false, OpenWorld = false)]
    [Description("Creates a new checklist as a draft; workers don't see it until it is tested and a person releases it in Workbook. A text with mistakes creates nothing and answers them by line: correct them and call again.")]
    public async Task<CallToolResult> CreateChecklist(
        [Description("The title, not used by another checklist.")] string title,
        [Description("The checklist's text in the checklist language (see checklist_language).")] string text,
        [Description("The customer it is for, if it is for one.")] string? customer = null,
        [Description("What it is for, in a sentence.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var read = await calls.Run(nameof(PreviewChecklist), body: new JsonObject { ["source"] = text }, cancellationToken: cancellationToken);
        if (!read.Ok)
            return Answer(read);
        if (read.Body?["diagnostics"] is JsonArray { Count: > 0 } mistakes)
            return Text("Nothing was created. The text has mistakes: " + mistakes.ToJsonString(Plain), error: true);

        var created = await calls.Run(nameof(global::Workbook.CreateChecklist),
            body: new JsonObject { ["title"] = title, ["customer"] = customer, ["description"] = description }, cancellationToken: cancellationToken);
        if (!created.Ok || (string?)created.Body?["id"] is not { } id)
            return Answer(created);
        var saved = await calls.Run(nameof(SaveDraft), new Dictionary<string, string> { ["checklist"] = id }, body: new JsonObject { ["draft"] = text },
            cancellationToken: cancellationToken);
        var answer = new JsonObject { ["id"] = id, ["state"] = nameof(ChecklistState.Draft), ["link"] = Link($"checklists/{id}/edit") };
        if (!saved.Ok)
        {
            answer["problem"] = "The checklist was created, but its text was not saved. Don't create it again; a person can paste the text at the link.";
            answer["refusal"] = saved.Body?.DeepClone();
        }
        return Text(answer.ToJsonString(Plain), error: !saved.Ok);
    }

    private Task<TarolAnswer> List(string name, Dictionary<string, string?> query, CancellationToken cancellationToken)
    {
        query["limit"] = TarolCalls.Text(PageSize);
        query["count"] = "true";
        return calls.Run(name, query: query, cancellationToken: cancellationToken);
    }

    // the app's routes are hash routes on the host's own address
    private string Link(string route)
    {
        if (configuration[WorkbookMcp.UrlKey] is { Length: > 0 } url)
            return $"{new Uri(url).GetLeftPart(UriPartial.Authority)}/#/{route}";
        var request = current.HttpContext!.Request;
        return $"{request.Scheme}://{request.Host}{request.PathBase}/#/{route}";
    }

    private static CallToolResult Answer(TarolAnswer answer) => answer switch
    {
        { Ok: true } => Text(answer.Body?.ToJsonString(Plain) ?? "{}"),
        { Status: StatusCodes.Status403Forbidden } => Text("The signed-in person's role does not allow this.", error: true),
        _ => Text($"Refused ({answer.Status}): {answer.Body?.ToJsonString(Plain)}", error: true),
    };

    private static CallToolResult Text(string text, bool error = false) => new() { Content = [new TextContentBlock { Text = text }], IsError = error };
}
