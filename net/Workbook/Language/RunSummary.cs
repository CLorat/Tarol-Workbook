using System.Globalization;

namespace Workbook.Language;

/// <summary>What a run's summary says (decision W-44): the lines of its checklist's <c>Summary:</c>, calculated.</summary>
/// <param name="Lines">The lines, in the checklist's order; none when it has no summary.</param>
public sealed record RunSummary(IReadOnlyList<SummaryResult> Lines);

/// <summary>A calculated line.</summary>
/// <param name="Label">What it is, as the checklist writes it.</param>
/// <param name="Value">The value with its unit, <c>—</c> when there is nothing to calculate; <see langword="null"/> when
/// <paramref name="Parts"/> hold one each.</param>
/// <param name="Detail">What the value leaves out (<c>11 of 12 answered</c>), or <see langword="null"/>.</param>
/// <param name="Parts">For a time in a For each: one per instance; empty otherwise.</param>
public sealed record SummaryResult(string Label, string? Value, string? Detail, IReadOnlyList<SummaryPart> Parts);

/// <summary>One instance's value.</summary>
/// <param name="Where">The instance: <c>Pallet 3</c>.</param>
/// <param name="Value">The value, or <c>—</c>.</param>
/// <param name="Detail">Why there is none, or <see langword="null"/>.</param>
public sealed record SummaryPart(string Where, string Value, string? Detail);

/// <summary>
/// Calculates a run's summary from its stored answers: only questions that show count, as in the report. It is the one
/// calculation; the phone and the PDF show what it says.
/// </summary>
public static class ChecklistSummary
{
    private const string None = "—";

    /// <summary>The summary of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <returns>The summary.</returns>
    public static RunSummary Of(RunDetails run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var definition = ChecklistDefinition.FromJson(run.Definition);
        if (definition.Summary is not { } lines)
            return new RunSummary([]);
        var answers = run.Answers.ToDictionary(a => a.Item.Value, a => a.Value.Value, StringComparer.Ordinal);
        var asked = ChecklistAnswers.Showing(definition, answers).ToList();
        var photos = run.Photos.CountBy(p => p.Item.Value, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        var times = Times(run);
        return new RunSummary([.. lines.Select(line => line.Measure switch
        {
            // the same number as the report's header and the list of runs
            Measure.Deviations => Plain(line, N(run.Deviations)),
            Measure.Count => Plain(line, N(asked.Where(a => a.Item.Key == line.Of).Sum(a => a.Item.Kind switch
            {
                ItemKind.Repeat => ChecklistAnswers.InstancesOf(definition, a, answers).Count(),
                ItemKind.Photo => photos.GetValueOrDefault(a.Key),
                _ => answers.ContainsKey(a.Key) ? 1 : 0,
            }))),
            Measure.Sum or Measure.Average or Measure.Lowest or Measure.Highest =>
                Number(line, [.. asked.Where(a => a.Item.Key == line.Of)], answers),
            _ => Time(line, definition, asked, times),
        })]);
    }

    private static SummaryResult Plain(SummaryLine line, string value, string? detail = null) => new(line.Label, value, detail, []);

    private static SummaryResult Number(SummaryLine line, List<Asked> asked, Dictionary<string, string> answers)
    {
        var numbers = asked.Select(a => answers.TryGetValue(a.Key, out var value) ? ChecklistAnswers.Decimal(value) : null).OfType<decimal>().ToList();
        var detail = numbers.Count < asked.Count ? $"{N(numbers.Count)} of {N(asked.Count)} answered" : null;
        if (numbers.Count == 0)
            return Plain(line, None, detail);
        decimal result;
        try
        {
            result = line.Measure switch
            {
                Measure.Sum => numbers.Sum(),
                // two decimals, or as many as the answers have
                Measure.Average => Math.Round(numbers.Average(), Math.Max(2, numbers.Max(n => (int)n.Scale)), MidpointRounding.AwayFromZero),
                Measure.Lowest => numbers.Min(),
                _ => numbers.Max(),
            };
        }
        catch (OverflowException)
        {
            return Plain(line, None, "the numbers are too large");
        }
        return Plain(line, N(result) + (asked[0].Item.Unit is { } unit ? " " + unit : ""), detail);
    }

    private static SummaryResult Time(SummaryLine line, ChecklistDefinition definition, List<Asked> asked, Dictionary<string, DateTimeOffset> times)
    {
        var scopes = definition.Scopes();
        var (from, to) = (line.Of!, line.To!);
        var inner = scopes[from].Count > scopes[to].Count ? from : to;
        var showing = asked.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        var pairs = new List<(string Where, TimeSpan? Took, string? Why)>();
        foreach (var one in asked.Where(a => a.Item.Key == inner))
        {
            var start = ChecklistAnswers.KeyIn(from, [.. one.Instances.Take(scopes[from].Count)]);
            var end = ChecklistAnswers.KeyIn(to, [.. one.Instances.Take(scopes[to].Count)]);
            // a question this instance doesn't ask has no time
            if (!showing.Contains(start) || !showing.Contains(end))
                continue;
            var where = string.Join(" · ", one.Instances.Select(i => i.Label));
            if (!times.TryGetValue(start, out var began))
                pairs.Add((where, null, $"{definition.Find(from)!.Label}: not answered"));
            else if (!times.TryGetValue(end, out var ended))
                pairs.Add((where, null, $"{definition.Find(to)!.Label}: not answered"));
            else if (ended < began)
                pairs.Add((where, null, $"{definition.Find(to)!.Label} was answered first"));
            else
                pairs.Add((where, ended - began, null));
        }
        if (line.Measure == Measure.Time)
        {
            return scopes[inner].Count > 0 && pairs.Count > 0
                ? new SummaryResult(line.Label, null, null, [.. pairs.Select(p => new SummaryPart(p.Where, Text(p.Took), p.Why))])
                : Plain(line, Text(pairs.FirstOrDefault().Took), pairs.FirstOrDefault().Why);
        }
        var took = pairs.Select(p => p.Took).OfType<TimeSpan>().Select(t => t.Ticks).ToList();
        var detail = took.Count < pairs.Count ? $"{N(took.Count)} of {N(pairs.Count)} measured" : null;
        if (took.Count == 0)
            return Plain(line, None, detail);
        return Plain(line, Text(TimeSpan.FromTicks(line.Measure switch
        {
            Measure.TotalTime => took.Sum(),
            Measure.AverageTime => took.Sum() / took.Count,
            Measure.ShortestTime => took.Min(),
            _ => took.Max(),
        })), detail);
    }

    // when each answer was given. A corrected answer (withdrawn and given again in one step) keeps the time it was first given:
    // fixing a typo later is no later scan. One that was cleared and given again counts from then.
    private static Dictionary<string, DateTimeOffset> Times(RunDetails run)
    {
        var first = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        var withdrawn = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var entry in run.Trail)
        {
            if (!entry.Item.TryGetValue(out ItemKey key) || !entry.At.TryGetValue(out DateTimeOffset at))
                continue;
            if (entry.Action == TrailAction.Withdrawn)
                withdrawn[key.Value] = at;
            else if (entry.Action == TrailAction.Answered
                && !(first.ContainsKey(key.Value) && (!withdrawn.Remove(key.Value, out var gone) || gone == at)))
                first[key.Value] = at;
        }
        return run.Answers.ToDictionary(a => a.Item.Value, a => first.GetValueOrDefault(a.Item.Value, a.At), StringComparer.Ordinal);
    }

    // "1 d 2 h 5 min", "1 h 5 min", "4 min 12 s", "35 s": seconds only below an hour
    private static string Text(TimeSpan? time)
    {
        if (time is not { } t)
            return None;
        var parts = new List<string>();
        if (t.Days > 0)
            parts.Add($"{N(t.Days)} d");
        if (t.Hours > 0)
            parts.Add($"{N(t.Hours)} h");
        if (t.Minutes > 0)
            parts.Add($"{N(t.Minutes)} min");
        if (t.TotalHours < 1 && (t.Seconds > 0 || parts.Count == 0))
            parts.Add($"{N(t.Seconds)} s");
        return string.Join(' ', parts);
    }

    private static string N(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
}
