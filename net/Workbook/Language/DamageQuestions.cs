using System.Globalization;

namespace Workbook.Language;

/// <summary>
/// The questions behind one line <c>Damage: damages</c> (W-52). They are written into the run's definition when it starts, from kinds of
/// questions there are already, so the phone, the offline outbox, the completion check and the PDF need no rules of their own:
/// one question per known damage, then whether there is a new one, how many, and for each where and what, with photos.
/// Their keys hold two hyphens, which no question an admin writes can have.
/// </summary>
public static class DamageQuestions
{
    /// <summary>The answer that a known damage is as it was.</summary>
    public const string AsKnown = "as known";

    /// <summary>The answer that a known damage got worse: a deviation, whose note says how.</summary>
    public const string Worse = "worse";

    /// <summary>The answer that a known damage is repaired.</summary>
    public const string Repaired = "repaired";

    private const int MostPhotos = 10;

    /// <summary>The definition with the questions in place of the line.</summary>
    /// <param name="definition">The checklist's definition.</param>
    /// <param name="damages">The asset's damages.</param>
    /// <returns>The definition a run keeps; the same when it has no such line.</returns>
    public static ChecklistDefinition Write(ChecklistDefinition definition, IReadOnlyList<Damage> damages)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(damages);
        IReadOnlyList<Item> In(IReadOnlyList<Item> items) =>
            [.. items.SelectMany(i => i.Kind == ItemKind.Damages ? Questions(i, damages) : [i with { Children = In(i.Children) }])];
        return definition with { Sections = [.. definition.Sections.Select(s => s with { Items = In(s.Items) })] };
    }

    /// <summary>What the answers say about the damages. A known one that is as it was, and a question that doesn't show, say nothing.</summary>
    /// <param name="definition">The run's definition.</param>
    /// <param name="answers">The answers by key, with their notes.</param>
    /// <param name="photos">The run's photos.</param>
    /// <returns>The findings, known damages first.</returns>
    public static IReadOnlyList<DamageFound> Found(ChecklistDefinition definition, IReadOnlyDictionary<string, Answer> answers, IReadOnlyList<PhotoOf> photos)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(photos);
        IReadOnlyList<Id<RunPhoto>> Of(string key) => [.. photos.Where(p => p.Item.Value == key).Select(p => p.Photo)];
        var found = new List<DamageFound>();
        foreach (var asked in ChecklistAnswers.Showing(definition, answers.ToDictionary(a => a.Key, a => a.Value.Value.Value, StringComparer.Ordinal)))
        {
            if (!answers.TryGetValue(asked.Key, out var answer))
                continue;
            if (asked.Item.Damage is { } damage)
            {
                if (answer.Value.Value == Worse)
                    found.Add(new DamageFound(DamageFinding.Worse, damage.Number, answer.Note.Map(n => OneLine(n.Value)), Of(asked.Key + "--photos")));
                else if (answer.Value.Value == Repaired)
                    found.Add(new DamageFound(DamageFinding.Repaired, damage.Number, Option.None, []));
            }
            else if (asked.Item.Key.EndsWith("--what", StringComparison.Ordinal))
            {
                found.Add(new DamageFound(DamageFinding.New, Option.None, OneLine(answer.Value.Value), Of(asked.Key[..^"what".Length] + "photos")));
            }
        }
        return found;
    }

    private static IEnumerable<Item> Questions(Item line, IReadOnlyList<Damage> damages)
    {
        foreach (var damage in damages.Where(d => !d.Repaired))
        {
            var key = $"{line.Key}--{damage.Number.ToString(CultureInfo.InvariantCulture)}";
            var since = damage.Since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + (damage.Reference.TryGetValue(out Reference from) ? $" ({from.Value})" : "");
            yield return Ask(line, key, $"Known damage {damage.Number.ToString(CultureInfo.InvariantCulture)}: {damage.What}", ItemKind.OneOf) with
            {
                Options = [AsKnown, Worse, Repaired],
                Expect = [AsKnown, Repaired],
                Hint = $"Known since {since}.",
                When = line.When,
                Damage = new KnownDamage(damage.Number, [.. damage.Photos.Select(p => p.Value)]),
                Children = [Ask(line, key + "--photos", "Photos of what got worse", ItemKind.Photo) with { Max = MostPhotos, Optional = true, When = new Condition([Worse], false) }],
            };
        }
        var count = line.Key + "--count";
        var yes = new Condition(["yes"], false);
        yield return Ask(line, line.Key + "--new", line.Label + ": anything new?", ItemKind.YesNo) with
        {
            Expect = ["no"],
            Hint = line.Hint,
            When = line.When,
            Children =
            [
                Ask(line, count, "How many new damages", ItemKind.Count) with { Min = 1, When = yes },
                Ask(line, line.Key + "--each", "new damage", ItemKind.Repeat) with
                {
                    When = yes,
                    Repeat = new Repeat(RepeatSource.Count, count, "new damage"),
                    Children =
                    [
                        Ask(line, line.Key + "--what", "Where and what", ItemKind.Text),
                        Ask(line, line.Key + "--photos", "Photos of the damage", ItemKind.Photo) with { Max = MostPhotos },
                    ],
                },
            ],
        };
    }

    private static Item Ask(Item line, string key, string label, ItemKind kind) =>
        new(key, label, kind, null, null, null, [], [], false, null, null, [], line.Line);

    private static string OneLine(string text) => text.ReplaceLineEndings(" ").Trim();
}
