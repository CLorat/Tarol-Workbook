using System.Globalization;

namespace Workbook.Language;

/// <summary>
/// What answers mean for a definition: whether an answer fits its item, whether it deviates, which items show, and whether a
/// run is complete. The server decides with these (the model's rules hasItem, fits, deviates and isComplete); the web app
/// shows the same (ui/src/lib/checklist.ts) and the PDF prints the items that show.
/// </summary>
public static class ChecklistAnswers
{
    /// <summary>A tick's answer.</summary>
    public const string Done = "done";

    /// <summary>Whether <paramref name="value"/> is an answer <paramref name="item"/> takes.</summary>
    /// <param name="item">The item.</param>
    /// <param name="value">The answer as the API takes it (numbers with a point, days as yyyy-mm-dd, a choice's options one per line).</param>
    /// <returns>Whether it fits.</returns>
    public static bool Fits(Item item, string value) => item.Kind switch
    {
        ItemKind.Check => value == Done,
        ItemKind.YesNo => value is "yes" or "no",
        ItemKind.Number => Decimal(value) is not null,
        ItemKind.Count => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
        ItemKind.Text or ItemKind.Scan => value.Trim().Length > 0 && TextChecks.Problems(item, value).Count == 0,
        ItemKind.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        ItemKind.OneOf => item.Options.Contains(value, StringComparer.Ordinal),
        ItemKind.Repeat => long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) && rows <= MaxInstances,
        ItemKind.ManyOf => Many(value) is { Count: > 0 } chosen
            && chosen.All(c => item.Options.Contains(c, StringComparer.Ordinal))
            && chosen.Distinct(StringComparer.Ordinal).Count() == chosen.Count,
        _ => false,
    };

    /// <summary>Whether a fitting answer is outside what the item expects: out of range, or not an expected choice.</summary>
    /// <param name="item">The item.</param>
    /// <param name="value">The answer.</param>
    /// <param name="day">The run's day (<see cref="DayOf"/>), which <c>today</c> in a date's range means; without it a relative
    /// bound expects nothing.</param>
    /// <returns>Whether it deviates; an answer that doesn't fit never does.</returns>
    public static bool Deviates(Item item, string value, DateOnly? day = null)
    {
        if (!Fits(item, value))
            return false;
        switch (item.Kind)
        {
            case ItemKind.Number or ItemKind.Count:
                var number = Decimal(value)!.Value;
                return (item.Min is { } min && number < min) || (item.Max is { } max && number > max);
            case ItemKind.YesNo or ItemKind.OneOf:
                return item.Expect.Count > 0 && !item.Expect.Contains(value, StringComparer.Ordinal);
            case ItemKind.Text or ItemKind.Scan:
                return (item.Format is { Expected: true } format && !TextChecks.Matches(format, value))
                    || (item.List is { Expected: true } list && !TextChecks.InList(list, value));
            case ItemKind.Date:
                var date = DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                return (Bound(item.From, day) is { } from && date < from) || (Bound(item.To, day) is { } to && date > to);
            default:
                return false;
        }
    }

    private static DateOnly? Bound(string? written, DateOnly? day) =>
        written is null ? null : written.StartsWith('t') ? (day is { } d ? DayBound(written, d) : null) : DayBound(written, DateOnly.MinValue);

    /// <summary>A date range's bound as a day: <c>today</c>, <c>today+14</c>, <c>today-1</c> from the run's day, or a day as written.</summary>
    /// <param name="written">The bound as the definition has it.</param>
    /// <param name="day">The run's day.</param>
    /// <returns>The day, or <see langword="null"/> when it is none.</returns>
    public static DateOnly? DayBound(string written, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (written.StartsWith("today", StringComparison.OrdinalIgnoreCase))
        {
            if (written.Length == 5)
                return day;
            return int.TryParse(written[5..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var days)
                && day.DayNumber + days >= DateOnly.MinValue.DayNumber && day.DayNumber + days <= DateOnly.MaxValue.DayNumber
                ? day.AddDays(days) : null;
        }
        return DateOnly.TryParseExact(written, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>The warehouse's time zone, in which a run's day is counted (decision W-24); the phone counts in the same.</summary>
    public const string Zone = "Europe/Berlin";

    private static readonly TimeZoneInfo WarehouseZone = TimeZoneInfo.FindSystemTimeZoneById(Zone);

    /// <summary>The run's day: the day it was started on, in the warehouse's time zone.</summary>
    /// <param name="startedAt">When the run was started.</param>
    /// <returns>The day.</returns>
    public static DateOnly DayOf(DateTimeOffset startedAt) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startedAt, WarehouseZone).DateTime);

    /// <summary>
    /// The answer key of the question a <c>same as</c> question is compared with: in the same instances as far as that question
    /// is in them (<c>pallet.2.sscc-on-paper</c> → <c>pallet.2.sscc</c>), or <see langword="null"/>.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answerKey">The answer key of the <c>same as</c> question.</param>
    /// <returns>The other answer key.</returns>
    public static string? SameAsKey(ChecklistDefinition definition, string answerKey)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (Resolve(definition, answerKey) is not { SameAs: { } same })
            return null;
        var depth = definition.Scopes()[same].Count;
        var parts = answerKey.Split('.');
        return string.Join('.', parts.Take(depth * 2).Append(same));
    }

    /// <summary>
    /// The answer key of the other answer of a <c>same as</c> pair that was given earlier and differs, or <see langword="null"/>:
    /// the pair's second answer is the deviation, whichever of the two comes second (as with <see cref="DuplicateOf"/>, only
    /// earlier answers count, so the deviation a saved answer has stays).
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers by answer key, in the order they were given.</param>
    /// <param name="answerKey">The answer key.</param>
    /// <param name="value">The answer.</param>
    /// <returns>The other answer's key, or <see langword="null"/>.</returns>
    public static string? DiffersFrom(ChecklistDefinition definition, IEnumerable<KeyValuePair<string, string>> answers, string answerKey, string value)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (Resolve(definition, answerKey) is not { } item)
            return null;
        var mine = SameAsKey(definition, answerKey);
        foreach (var (key, given) in answers)
        {
            if (key == answerKey)
                return null;
            // this one is the same as an earlier answer, or an earlier answer is the same as this one
            if ((key == mine || SameAsKey(definition, key) == answerKey) && !Same(item, given, value))
                return key;
        }
        return null;
    }

    /// <summary>
    /// The answer key of an earlier instance that gave a unique question's answer already (<c>pallet.2.sscc</c>), or
    /// <see langword="null"/>. Earlier: before the key in <paramref name="answers"/>' order (the order they were given), or any
    /// for an answer not given yet. Text compares without case and surrounding spaces, a number by its value.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers by answer key, in the order they were given.</param>
    /// <param name="answerKey">The answer's key.</param>
    /// <param name="value">The answer.</param>
    /// <returns>The earlier key, or <see langword="null"/>.</returns>
    public static string? DuplicateOf(ChecklistDefinition definition, IEnumerable<KeyValuePair<string, string>> answers, string answerKey, string value)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (Resolve(definition, answerKey) is not { Unique: true } item)
            return null;
        foreach (var (key, given) in answers)
        {
            if (key == answerKey)
                return null;
            if (key.EndsWith("." + item.Key, StringComparison.Ordinal) && Same(item, given, value) && Resolve(definition, key) == item)
                return key;
        }
        return null;
    }

    /// <summary>Whether two answers to an item are the same: text without case and surrounding spaces, a number by its value.</summary>
    /// <param name="item">The item.</param>
    /// <param name="a">One answer.</param>
    /// <param name="b">The other.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool Same(Item item, string a, string b) =>
        item.Kind is ItemKind.Number or ItemKind.Count && Decimal(a) is { } x && Decimal(b) is { } y
            ? x == y
            : string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an answer deviates: from what its item expects, or as a unique question's earlier answer (<see cref="DuplicateOf"/>).</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers by answer key, in the order they were given.</param>
    /// <param name="answerKey">The answer's key.</param>
    /// <param name="value">The answer.</param>
    /// <returns>Whether it deviates.</returns>
    /// <param name="day">The run's day, for a date's range.</param>
    public static bool Deviates(ChecklistDefinition definition, IEnumerable<KeyValuePair<string, string>> answers, string answerKey, string value,
        DateOnly? day = null)
    {
        if (Resolve(definition, answerKey) is not { } item)
            return false;
        if (Deviates(item, value, day))
            return true;
        if (!Fits(item, value))
            return false;
        var list = answers as IReadOnlyCollection<KeyValuePair<string, string>> ?? answers.ToList();
        return DuplicateOf(definition, list, answerKey, value) is not null || DiffersFrom(definition, list, answerKey, value) is not null;
    }

    /// <summary>The most instances a repeat has: a larger count or more rows ask no more.</summary>
    public const int MaxInstances = 100;

    /// <summary>
    /// The items that show for the answers, each with the key its answer is stored under: the top ones, those whose condition
    /// holds, and a repeat's items once per instance (<c>pallet.3.label</c>). Groups and repeats are listed too, before their items.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers by answer key.</param>
    /// <returns>The items, depth first.</returns>
    public static IEnumerable<Asked> Showing(ChecklistDefinition definition, IReadOnlyDictionary<string, string> answers) =>
        definition.Sections.SelectMany(s => Showing(definition, s, answers));

    /// <summary>The items of one section that show for the answers (none when the section doesn't show; <see cref="Showing(ChecklistDefinition, IReadOnlyDictionary{string, string})"/>).</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="section">One of its sections.</param>
    /// <param name="answers">The answers by answer key.</param>
    /// <returns>The items, depth first.</returns>
    public static IEnumerable<Asked> Showing(ChecklistDefinition definition, Section section, IReadOnlyDictionary<string, string> answers)
    {
        var context = new Context(definition, answers);
        if (section.When is { } when && !context.Holds(when, null, []))
            return [];
        // a group at the top has its own condition
        return section.Items.Where(i => i.When is not { } condition || context.Holds(condition, null, []))
            .SelectMany(i => context.Visit(i, [], 0));
    }

    /// <summary>The instances of a repeat that shows: 1 … n of its count or rows, or the chosen options.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="repeat">The repeat, as <see cref="Showing(ChecklistDefinition, IReadOnlyDictionary{string, string})"/> lists it.</param>
    /// <param name="answers">The answers by answer key.</param>
    /// <returns>The instances.</returns>
    public static IEnumerable<Instance> InstancesOf(ChecklistDefinition definition, Asked repeat, IReadOnlyDictionary<string, string> answers)
    {
        ArgumentNullException.ThrowIfNull(repeat);
        return new Context(definition, answers).Instances(repeat.Item, repeat.Instances);
    }

    /// <summary>Whether a section shows for the answers: it has no condition, or its condition holds.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="section">The section.</param>
    /// <param name="answers">The answers by answer key.</param>
    /// <returns>Whether it shows.</returns>
    public static bool Shows(ChecklistDefinition definition, Section section, IReadOnlyDictionary<string, string> answers) =>
        section.When is not { } when || new Context(definition, answers).Holds(when, null, []);

    /// <summary>The key an item's answer is stored under in the instances: <c>pallet.3.</c> before the item's key per repeat.</summary>
    /// <param name="key">The item's key.</param>
    /// <param name="instances">The repeats' instances around it, outermost first.</param>
    /// <returns>The answer key.</returns>
    public static string KeyIn(string key, IReadOnlyList<Instance> instances) =>
        string.Concat(instances.Select(i => $"{i.Repeat}.{i.Id}.")) + key;

    /// <summary>
    /// The item an answer key names (<c>seal-intact</c>, <c>pallet.3.label</c>), or <see langword="null"/>: an unknown key, an
    /// item that isn't answered (a group, a repeat without rows), or instances that don't fit its repeats.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answerKey">The answer key.</param>
    /// <returns>The item.</returns>
    public static Item? Resolve(ChecklistDefinition definition, string answerKey)
    {
        var parts = answerKey.Split('.');
        if (parts.Length % 2 == 0)
            return null;
        var item = definition.Find(parts[^1]);
        if (item is null || !item.Answered)
            return null;
        var scope = definition.Scopes()[item.Key];
        if (scope.Count != parts.Length / 2)
            return null;
        for (var i = 0; i < scope.Count; i++)
        {
            if (parts[2 * i] != scope[i] || definition.Find(scope[i]) is not { Repeat: { } repeat } || !Valid(definition, repeat, parts[(2 * i) + 1]))
                return null;
        }
        return item;
    }

    // an instance's id: 1 … MaxInstances for a count and rows, an option's key for choices
    private static bool Valid(ChecklistDefinition definition, Repeat repeat, string id) => repeat.Source switch
    {
        RepeatSource.Choices => definition.Find(repeat.Of!) is { } choice && choice.Options.Any(o => ChecklistParser.KeyOf(o) == id),
        _ => int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= MaxInstances
            && id == n.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// Whether every required item that shows is answered, every deviation has a note, and every photo question that shows has
    /// its photos.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers: the answer key, the value, and whether it has a note.</param>
    /// <param name="photos">The answer key of each photo the run holds; none when left out.</param>
    /// <returns>Whether the run can be completed.</returns>
    /// <param name="day">The run's day, for a date's range.</param>
    public static bool IsComplete(ChecklistDefinition definition, IEnumerable<(string Item, string Value, bool Noted)> answers,
        IEnumerable<string>? photos = null, DateOnly? day = null)
    {
        var list = answers.ToList();
        var given = list.ToDictionary(a => a.Item, a => a, StringComparer.Ordinal);
        var order = list.Select(a => KeyValuePair.Create(a.Item, a.Value)).ToList();
        var values = given.ToDictionary(a => a.Key, a => a.Value.Value, StringComparer.Ordinal);
        var taken = (photos ?? []).CountBy(p => p, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        foreach (var asked in Showing(definition, values))
        {
            // a group has no answer, and a repeat's rows may be none
            if (asked.Item.Kind is ItemKind.Group or ItemKind.Repeat)
                continue;
            if (asked.Item.Kind == ItemKind.Photo)
            {
                if (!EnoughPhotos(asked.Item, taken.GetValueOrDefault(asked.Key)))
                    return false;
                continue;
            }
            if (!given.TryGetValue(asked.Key, out var answer))
            {
                if (!asked.Item.Optional)
                    return false;
                continue;
            }
            if (Deviates(definition, order, asked.Key, answer.Value, day) && !answer.Noted)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Whether an answer replaces a saved one that differs in its value or its note, so it needs a reason (decision W-19). A
    /// repeat's rows growing (2 → 3) replace nothing: the rows there are kept; fewer rows hide answers, so they need one.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="saved">The saved answer at that key, or <see langword="null"/>.</param>
    /// <param name="answerKey">The answer key.</param>
    /// <param name="value">The new value.</param>
    /// <param name="note">The new note.</param>
    /// <returns>Whether a reason is needed.</returns>
    public static bool Overwrites(ChecklistDefinition definition, (string Value, string? Note)? saved, string answerKey, string value, string? note)
    {
        if (saved is not { } before || (before.Value == value && before.Note == note))
            return false;
        var growing = Resolve(definition, answerKey) is { Kind: ItemKind.Repeat }
            && int.TryParse(before.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var had)
            && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var has)
            && has > had && before.Note == note;
        return !growing;
    }

    /// <summary>The most photos a photo question takes.</summary>
    public const int MaxPhotos = 20;

    /// <summary>Whether a photo question has its photos: none for an optional one, else at least its least (1 by default).</summary>
    /// <param name="item">The photo question.</param>
    /// <param name="count">The photos it has.</param>
    /// <returns>Whether that is enough.</returns>
    public static bool EnoughPhotos(Item item, int count) =>
        (count == 0 && item.Optional) || count >= (int)(item.Min ?? 1);

    /// <summary>Whether the answer key names a photo question that takes one more photo.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answerKey">The answer key (<c>pallet.3.photo-of-the-damage</c>).</param>
    /// <param name="photos">The answer key of each photo the run holds.</param>
    /// <returns>Whether a photo may be added there.</returns>
    public static bool TakesPhoto(ChecklistDefinition definition, string answerKey, IEnumerable<string> photos) =>
        Resolve(definition, answerKey) is { Kind: ItemKind.Photo } item
        && photos.Count(p => p == answerKey) < (int)(item.Max ?? MaxPhotos);

    /// <summary>A number as the API sends it: invariant, with a point.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static decimal? Decimal(string value) =>
        decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>A many-of answer's options: one per line.</summary>
    /// <param name="value">The answer.</param>
    /// <returns>The options.</returns>
    public static IReadOnlyList<string> Many(string value) =>
        value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // the answers and the definition while finding what shows
    private sealed class Context(ChecklistDefinition definition, IReadOnlyDictionary<string, string> answers)
    {
        private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> scopes = definition.Scopes();

        public IEnumerable<Asked> Visit(Item item, IReadOnlyList<Instance> instances, int depth)
        {
            yield return new Asked(item, KeyIn(item.Key, instances), instances, depth);
            if (item.Kind == ItemKind.Repeat)
            {
                foreach (var instance in Instances(item, instances))
                {
                    IReadOnlyList<Instance> within = [.. instances, instance];
                    foreach (var child in item.Children.Where(c => c.When is not { } when || Holds(when, item, within)))
                    {
                        foreach (var asked in Visit(child, within, depth + 1))
                            yield return asked;
                    }
                }
                yield break;
            }
            // a group's items stand where the group stands; a question's below it
            var inner = item.Kind == ItemKind.Group ? depth : depth + 1;
            foreach (var child in item.Children.Where(c => c.When is not { } when ? item.Kind == ItemKind.Group : Holds(when, item, instances)))
            {
                foreach (var asked in Visit(child, instances, inner))
                    yield return asked;
            }
        }

        // a repeat's instances in this place: 1 … n of its count or rows, or the chosen options
        public IEnumerable<Instance> Instances(Item repeat, IReadOnlyList<Instance> instances)
        {
            var spec = repeat.Repeat!;
            var noun = spec.Noun.Length > 0 ? char.ToUpperInvariant(spec.Noun[0]) + spec.Noun[1..] : spec.Noun;
            if (spec.Source == RepeatSource.Choices)
            {
                var choice = definition.Find(spec.Of!);
                if (choice is null || !answers.TryGetValue(AnswerKey(choice.Key, instances), out var chosen))
                    yield break;
                var options = choice.Kind == ItemKind.ManyOf ? Many(chosen) : [chosen];
                foreach (var option in choice.Options.Where(o => options.Contains(o, StringComparer.Ordinal)).Take(MaxInstances))
                    yield return new Instance(repeat.Key, ChecklistParser.KeyOf(option), option);
                yield break;
            }
            var counted = spec.Source == RepeatSource.Count ? AnswerKey(spec.Of!, instances) : KeyIn(repeat.Key, instances);
            if (!answers.TryGetValue(counted, out var text) || !long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                yield break;
            for (var i = 1; i <= Math.Min(n, MaxInstances); i++)
                yield return new Instance(repeat.Key, i.ToString(CultureInfo.InvariantCulture), $"{noun} {i}");
        }

        // the answer key of an item seen from inside these instances: the instances of its own repeats
        private string AnswerKey(string key, IReadOnlyList<Instance> instances)
        {
            var scope = scopes.TryGetValue(key, out var found) ? found : [];
            return KeyIn(key, instances.Where(i => scope.Contains(i.Repeat, StringComparer.Ordinal)).ToList());
        }

        public bool Holds(Condition condition, Item? parent, IReadOnlyList<Instance> instances)
        {
            var target = condition.Of is { } of ? definition.Find(of) : parent;
            if (target is null || !answers.TryGetValue(AnswerKey(target.Key, instances), out var answer))
                return false;
            var met = Meets(condition, target, answer);
            return condition.Not ? !met : met;
        }

        private static bool Meets(Condition condition, Item target, string answer)
        {
            if (condition.Deviation && Deviates(target, answer))
                return true;
            if (condition.Ranged)
            {
                return Decimal(answer) is { } number && (condition.Min is not { } min || number >= min)
                    && (condition.Max is not { } max || number <= max);
            }
            return target.Kind == ItemKind.ManyOf
                ? Many(answer).Any(a => condition.Values.Contains(a, StringComparer.Ordinal))
                : condition.Values.Contains(answer, StringComparer.Ordinal);
        }
    }
}

/// <summary>One item as asked for the answers: where its answer is stored, and the repeats' instances it is asked in.</summary>
/// <param name="Item">The item.</param>
/// <param name="Key">Its answer key (<c>pallet.3.label</c>).</param>
/// <param name="Instances">The instances around it, outermost first; empty for an item asked once.</param>
/// <param name="Depth">How far it is indented: one more below a question that shows it and in a repeat's instance.</param>
public sealed record Asked(Item Item, string Key, IReadOnlyList<Instance> Instances, int Depth);

/// <summary>One instance of a repeat.</summary>
/// <param name="Repeat">The repeat's key.</param>
/// <param name="Id">Its id in answer keys: <c>1</c> … for a count and rows, the option's key for choices.</param>
/// <param name="Label">What the worker reads: "Pallet 3", or the chosen option.</param>
public sealed record Instance(string Repeat, string Id, string Label);
