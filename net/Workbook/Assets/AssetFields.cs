using System.Globalization;
using Workbook.Language;

namespace Workbook;

/// <summary>
/// The one check of an asset's values against the fields an admin defined for its type (W-49). The app mirrors it
/// (<c>ui/src/lib/assets.ts</c>) to show what is wrong at each field before it saves; the server decides.
/// </summary>
public static class AssetFields
{
    /// <summary>
    /// A browser holds every number as a double, which keeps 15 digits whatever they are: with more, the next save of the form would
    /// store a rounded number without a word.
    /// </summary>
    private const int MostDigits = 15;

    /// <summary>
    /// Reads what was sent. A field that isn't named keeps its value: the form may be older than the field. A value that stays the same
    /// is not checked again, so a definition made stricter refuses no change of another field.
    /// </summary>
    /// <param name="fields">The type's fields.</param>
    /// <param name="stored">What is filled in.</param>
    /// <param name="sent">What the caller sent; one without content empties its field.</param>
    /// <returns>The values after the save in the order of the fields, the changed ones, or the first thing that is wrong.</returns>
    public static ValuesRead Read(IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> sent)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(sent);
        var after = stored.ToDictionary(v => v.Field);
        var named = new HashSet<FieldKey>();
        var changed = new List<FieldValue>();
        foreach (var value in sent)
        {
            if (!named.Add(value.Field))
                return Wrong(ValueProblem.Twice);
            if (fields.FirstOrDefault(f => f.Key == value.Field) is not { } field)
                return Wrong(ValueProblem.Unknown);
            var before = after.GetValueOrDefault(value.Field);
            if (IsEmpty(value))
            {
                if (after.Remove(value.Field))
                    changed.Add(value);
            }
            else if (value != before)
            {
                if (ProblemOf(field, value) is var problem and not ValueProblem.Fits)
                    return Wrong(problem);
                after[value.Field] = value;
                changed.Add(value);
            }
        }
        return new ValuesRead(ValueProblem.Fits, [.. fields.Select(f => after.GetValueOrDefault(f.Key)).OfType<FieldValue>()], changed);

        static ValuesRead Wrong(ValueProblem problem) => new(problem, [], []);
    }

    /// <summary>Whether what was sent is stored already; a field sent without content, whether it is empty.</summary>
    /// <param name="stored">What is filled in.</param>
    /// <param name="sent">What the caller sent.</param>
    /// <returns>Whether a save would change nothing.</returns>
    public static bool Holds(IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> sent)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(sent);
        return sent.All(v => IsEmpty(v) ? stored.All(s => s.Field != v.Field) : stored.Contains(v));
    }

    /// <summary>What is stored with what a completed checklist found out laid over it. Nothing is refused: what doesn't fit its field shows
    /// on the asset as something to do.</summary>
    /// <param name="stored">What is filled in.</param>
    /// <param name="found">What the checklist found out; every one has content.</param>
    /// <returns>The values after it, and the changed ones.</returns>
    public static ValuesRead LaidOver(IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> found)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(found);
        var changed = found.Where(v => !stored.Contains(v)).ToList();
        return new ValuesRead(ValueProblem.Fits, [.. stored.Select(s => changed.FirstOrDefault(c => c.Field == s.Field) ?? s),
            .. changed.Where(c => stored.All(s => s.Field != c.Field))], changed);
    }

    /// <summary>What is wrong with a value that is filled in, by the field as it is now.</summary>
    /// <param name="field">The field.</param>
    /// <param name="value">The value.</param>
    /// <returns><see cref="ValueProblem.Fits"/> when nothing is.</returns>
    public static ValueProblem ProblemOf(AssetField field, FieldValue value)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(value);
        if (field.Retired)
            return ValueProblem.Unused;
        var text = field.Kind is FieldKind.FreeText or FieldKind.Choice;
        var number = field.Kind is FieldKind.WholeNumber or FieldKind.DecimalNumber;
        if (value.Text.IsSome != text || value.Number.IsSome != number
            || value.Date.IsSome != (field.Kind == FieldKind.CalendarDate) || value.Flag.IsSome != (field.Kind == FieldKind.YesNo))
            return ValueProblem.Kind;
        if (field.Kind == FieldKind.Choice && value.Text.TryGetValue(out string? entry) && !field.Choices.Any(c => c.Value == entry))
            return ValueProblem.Entry;
        if (FormatOf(field) is { } format && value.Text.TryGetValue(out string? line) && !TextChecks.Matches(format, line))
            return ValueProblem.Written;
        if (!value.Number.TryGetValue(out decimal amount))
            return ValueProblem.Fits;
        if (field.Kind == FieldKind.WholeNumber && amount != decimal.Truncate(amount))
            return ValueProblem.Decimals;
        if (Digits(amount) > MostDigits)
            return ValueProblem.Digits;
        return (field.Min.TryGetValue(out decimal min) && amount < min) || (field.Max.TryGetValue(out decimal max) && amount > max)
            ? ValueProblem.Limits : ValueProblem.Fits;
    }

    /// <summary>How a field's text is written, as a checklist's <c>expect pattern</c> says it (W-53).</summary>
    /// <param name="field">The field.</param>
    /// <returns>The format, or <see langword="null"/> when any text goes.</returns>
    public static Format? FormatOf(AssetField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Kind == FieldKind.FreeText && field.Pattern.TryGetValue(out FieldPattern pattern)
            ? new Format(FormatKind.Pattern, [pattern.Value], pattern.Value, field.Meaning.TryGetValue(out PatternMeaning meaning) ? meaning.Value : null, true)
            : null;
    }

    private static bool IsEmpty(FieldValue value) => value.Text.IsNone && value.Number.IsNone && value.Date.IsNone && value.Flag.IsNone;

    /// <summary>The digits as they are written, without the zeros around them.</summary>
    private static int Digits(decimal number) =>
        Math.Abs(number).ToString(CultureInfo.InvariantCulture).Replace(".", "", StringComparison.Ordinal).Trim('0').Length;
}
