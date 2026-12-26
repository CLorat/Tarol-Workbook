using Microsoft.Extensions.Logging;
using Workbook.Language;

namespace Workbook;

// The operations' code (model/operations.tarol, decision W-30): the entries that change nothing. Tarol maps them, binds and checks
// their input, grants them by role and answers their errors; what is left here is what each one does.

/// <summary>The editor's live preview: the text read as publishing reads it (<see cref="ChecklistParser"/>), nothing stored.</summary>
public sealed partial class PreviewChecklistOperation
{
    /// <inheritdoc />
    public partial Task<Result<ParseResult>> Run(PreviewChecklist input, ChangeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Task.FromResult<Result<ParseResult>>(ChecklistParser.Parse(input.Source.Value));
    }
}

/// <summary>The language's description and the prompt for a chat AI (<see cref="ChecklistLanguage"/>), and whether the server has an AI.</summary>
/// <param name="ai">The AI client; registered only when <see cref="AiSettings"/> are complete.</param>
public sealed partial class DescribeChecklistLanguageOperation(ChecklistAi? ai)
{
    /// <inheritdoc />
    public partial Task<Result<LanguageInfo>> Run(DescribeChecklistLanguage input, ChangeContext context, CancellationToken cancellationToken) =>
        Task.FromResult<Result<LanguageInfo>>(new LanguageInfo(ChecklistLanguage.Description, ChecklistLanguage.Prompt, ai is not null));
}

/// <summary>Has the AI write a checklist or change the editor's text (<see cref="ChecklistAi"/>); the text lands in the editor, unsaved.</summary>
/// <param name="logger">Logs why the AI failed: its answer, without the key.</param>
/// <param name="ai">The AI client; without it every call answers <see cref="WorkbookErrors.AiUnavailable"/>.</param>
public sealed partial class DraftChecklistOperation(ILogger<DraftChecklistOperation> logger, ChecklistAi? ai)
{
    /// <inheritdoc />
    public async partial Task<Result<DraftResult>> Run(DraftChecklist input, ChangeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        // the value's length is checked by Tarol; a request of spaces only says nothing
        if (input.Request.Value.Trim().Length == 0)
            return Invalid.Field("request", WorkbookErrors.RequestEmpty);
        if (ai is null)
            return Error.Unavailable(WorkbookErrors.AiUnavailable, "No AI is configured: the server needs Workbook:Ai:Endpoint, Model and Key.");
        try
        {
            return await ai.Draft(input.Request.Value, input.Source.Map(s => s.Value).GetValueOrDefault(""), cancellationToken);
        }
        catch (AiException error)
        {
            AiLog.Failed(logger, error.Message);
            return Error.Unavailable(WorkbookErrors.AiUnavailable, error.Message);
        }
    }
}

/// <summary>A run's summary (<see cref="ChecklistSummary"/>, W-44): the run is read and granted by Tarol, as its view is.</summary>
public sealed partial class SummarizeRunOperation
{
    /// <inheritdoc />
    public partial Task<Result<RunSummary>> Run(SummarizeRun input, ChangeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Task.FromResult<Result<RunSummary>>(ChecklistSummary.Of(RunDetails.From(context.Read<Run>())));
    }
}

/// <summary>Lays a run out as a PDF: QuestPDF, in the host (its licence and fonts are the host's).</summary>
public interface IRunReport
{
    /// <summary>Writes the report of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <param name="photos">The photos of each answer key, oldest first.</param>
    /// <param name="trail">Whether it ends with the audit trail; earlier answers, struck through with their reasons, are always in it.</param>
    /// <param name="elsewhere">For answers of <c>unique across runs</c> questions: the other runs that gave them.</param>
    /// <returns>The PDF's bytes.</returns>
    byte[] Write(RunDetails run, IReadOnlyDictionary<string, IReadOnlyList<byte[]>> photos, bool trail,
        IReadOnlyDictionary<string, IReadOnlyList<OtherRun>> elsewhere);
}

/// <summary>
/// A filled-in checklist as a PDF to download: the run (read and granted by Tarol, as its view is), its photos, the other runs of its
/// <c>unique across runs</c> answers, laid out by <see cref="IRunReport"/>. With <c>trail</c> it ends with the audit trail (W-19).
/// </summary>
/// <param name="report">The layout.</param>
/// <param name="reader">Reads the photos.</param>
/// <param name="files">Opens the photos' files.</param>
/// <param name="readModels">The runs read model, for the other runs.</param>
/// <param name="people">Names the users of the answers and the trail.</param>
public sealed partial class PrintRunOperation(IRunReport report, IAggregateReader reader, IFileStore files, IReadModels readModels, IUserNames people)
{
    /// <inheritdoc />
    public async partial Task<Result<FileAnswer>> Run(PrintRun input, ChangeContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var run = RunDetails.From(context.Read<Run>());
        var photos = await Photos(run, context, cancellationToken);
        var elsewhere = await RunsElsewhere.Of(readModels, context.Operation, run, cancellationToken);
        return new FileAnswer(report.Write(await Named(run, context, cancellationToken), photos, input.Trail, elsewhere), FileName(run, input.Trail));
    }

    // the people's names instead of their ids, where the users directory knows them (W-47): forgotten since, it is the id again
    private async Task<RunDetails> Named(RunDetails run, ChangeContext context, CancellationToken cancellationToken)
    {
        string[] ids = [.. run.Trail.Select(t => t.By.GetValueOrDefault("")).Concat(run.Answers.Select(a => a.By)).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal)];
        if (ids.Length == 0)
            return run;
        var names = (await people.Find(context.Operation.Tenant, ids, cancellationToken)).ToDictionary(n => n.Id, n => n.Name, StringComparer.Ordinal);
        return run with
        {
            Answers = [.. run.Answers.Select(a => a with { By = names.GetValueOrDefault(a.By, a.By) })],
            Trail = [.. run.Trail.Select(t => t with { By = t.By.Map(by => names.GetValueOrDefault(by, by)) })],
        };
    }

    // the run's photos, read and decrypted for the caller's tenant: reading the run was allowed, and its photos are part of it
    private async Task<IReadOnlyDictionary<string, IReadOnlyList<byte[]>>> Photos(RunDetails run, ChangeContext context, CancellationToken cancellationToken)
    {
        var byKey = new Dictionary<string, IReadOnlyList<byte[]>>(StringComparer.Ordinal);
        foreach (var group in run.Photos.GroupBy(p => p.Item.Value, StringComparer.Ordinal))
        {
            var photos = new List<byte[]>();
            foreach (var of in group)
            {
                // a photo gone since is left out
                if (!(await reader.Load(of.Photo, context.Operation, cancellationToken)).TryGetValue(out RunPhoto? photo) || photo.Photo is not { } file)
                    continue;
                if (!(await files.Open(context.Operation, file, cancellationToken)).TryGetValue(out Stream? content))
                    continue;
                await using (content)
                {
                    using var copy = new MemoryStream();
                    await content.CopyToAsync(copy, cancellationToken);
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
        ArgumentNullException.ThrowIfNull(run);
        var name = ChecklistParser.KeyOf($"{run.Reference.Value} {run.Title.Value}");
        return (run.Test ? "test-" : "") + (name.Length > 0 ? name : "checklist") + (trail ? "-with-audit-trail" : "") + ".pdf";
    }
}

internal static partial class AiLog
{
    [LoggerMessage(EventId = 2001, Level = LogLevel.Warning, Message = "The AI could not write a checklist: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
