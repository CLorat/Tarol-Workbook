using Tarol.Kernel;
using Workbook.Language;

namespace Workbook;

/// <summary>Another run that gave a <c>unique across runs</c> question's answer: its reference, who and when.</summary>
/// <param name="Reference">The other run's reference.</param>
/// <param name="PerformedBy">Who filled it in.</param>
/// <param name="StartedAt">When it was started.</param>
/// <param name="Key">The answer key there (<c>pallet.2.sscc</c>).</param>
public sealed record OtherRun(string Reference, string PerformedBy, DateTimeOffset StartedAt, string Key);

/// <summary>
/// Finds the other runs of a checklist that gave a <c>unique across runs</c> question's answer (decision W-26). A change never
/// reads a read model, as it lags the commit, so this is not a guard: the phone asks it while the worker answers and asks for
/// a note, the PDF names the run. Cancelled runs don't count.
/// </summary>
public static class RunsElsewhere
{
    private const int PageSize = 200;

    /// <summary>The other runs of <paramref name="checklist"/> whose answer to the same question is <paramref name="value"/>.</summary>
    /// <param name="store">The runs read model.</param>
    /// <param name="tenant">The caller's tenant.</param>
    /// <param name="run">The run asking, left out.</param>
    /// <param name="checklist">The checklist.</param>
    /// <param name="definition">The run's definition.</param>
    /// <param name="answerKey">The answer key in the run asking.</param>
    /// <param name="value">The answer.</param>
    /// <param name="test">Whether the run asking is a test run: it is compared with test runs only, a real one with real ones only (W-45).</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The other runs, the earliest first; none when the question is not unique across runs.</returns>
    public static async Task<IReadOnlyList<OtherRun>> Find(IReadModelStore<RunsRow> store, Guid tenant, Guid run, Guid checklist,
        ChecklistDefinition definition, string answerKey, string value, bool test, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (ChecklistAnswers.Resolve(definition, answerKey) is not { AcrossRuns: true } item)
            return [];
        var found = new List<OtherRun>();
        string? after = null;
        do
        {
            var page = await store.Search(new ListQuery(tenant)
            {
                Filters = [new ColumnFilter("checklist", checklist)],
                Limit = PageSize,
                After = after,
            }, cancellationToken);
            if (!page.TryGetValue(out Page<RunsRow>? rows))
                break;
            foreach (var row in rows.Items)
            {
                if (row.Id == run || row.Test != test || row.State == RunState.Cancelled)
                    continue;
                // the same question in any instance of the other run, with the same answer
                var same = row.Answers.FirstOrDefault(a => a.Item.Value.Split('.')[^1] == item.Key && ChecklistAnswers.Same(item, a.Value.Value, value));
                if (same is not null)
                    found.Add(new OtherRun(row.Reference, row.PerformedBy, row.StartedAt, same.Item.Value));
            }
            after = rows.Next;
        }
        while (after is not null);
        return [.. found.OrderBy(f => f.StartedAt)];
    }

    /// <summary>For each answer of a <c>unique across runs</c> question in a run: the other runs that gave it (the PDF).</summary>
    /// <param name="readModels">The read models.</param>
    /// <param name="context">The caller's operation (its tenant).</param>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The other runs by answer key; only keys that have some.</returns>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<OtherRun>>> Of(IReadModels readModels, OperationContext context, RunDetails run,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readModels);
        ArgumentNullException.ThrowIfNull(run);
        var byKey = new Dictionary<string, IReadOnlyList<OtherRun>>(StringComparer.Ordinal);
        var definition = ChecklistDefinition.FromJson(run.Definition);
        if (!definition.AllItems().Any(i => i.AcrossRuns))
            return byKey;
        var store = readModels.Store<RunsRow>();
        foreach (var answer in run.Answers)
        {
            var others = await Find(store, TenantOf(context.Tenant), run.Id, run.Checklist.Value, definition, answer.Item.Value, answer.Value.Value, run.Test, cancellationToken);
            if (others.Count > 0)
                byKey[answer.Item.Value] = others;
        }
        return byKey;
    }

    // a list is always one tenant's; no tenant (this app has one) is the empty id, as the lists read it
    /// <summary>The tenant's id as the lists read it: the empty id when there is none (this app has one).</summary>
    /// <param name="tenant">The caller's tenant.</param>
    /// <returns>The id.</returns>
    public static Guid TenantOf(Option<Id<ITenant>> tenant) => tenant.Map(t => t.Value).GetValueOrDefault(Guid.Empty);
}
