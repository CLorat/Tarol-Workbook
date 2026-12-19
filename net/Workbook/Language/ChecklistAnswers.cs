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
        ItemKind.Text => value.Trim().Length > 0,
        ItemKind.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        ItemKind.OneOf => item.Options.Contains(value, StringComparer.Ordinal),
        ItemKind.ManyOf => Many(value) is { Count: > 0 } chosen
            && chosen.All(c => item.Options.Contains(c, StringComparer.Ordinal))
            && chosen.Distinct(StringComparer.Ordinal).Count() == chosen.Count,
        _ => false,
    };

    /// <summary>Whether a fitting answer is outside what the item expects: out of range, or not an expected choice.</summary>
    /// <param name="item">The item.</param>
    /// <param name="value">The answer.</param>
    /// <returns>Whether it deviates; an answer that doesn't fit never does.</returns>
    public static bool Deviates(Item item, string value)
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
            default:
                return false;
        }
    }

    /// <summary>The items that show for the answers: the top ones, and those whose parent's answer meets their condition.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers by item key.</param>
    /// <returns>The items, depth first.</returns>
    public static IEnumerable<Item> Showing(ChecklistDefinition definition, IReadOnlyDictionary<string, string> answers) =>
        definition.Sections.SelectMany(s => s.Items.SelectMany(i => Showing(i, answers)));

    /// <summary>Whether an item shows below its parent for the parent's answer.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="child">The item below it.</param>
    /// <param name="answers">The answers by item key.</param>
    /// <returns>Whether it shows.</returns>
    public static bool Shows(Item parent, Item child, IReadOnlyDictionary<string, string> answers)
    {
        if (child.When is not { } when || !answers.TryGetValue(parent.Key, out var answer))
            return false;
        return when.Values.Contains(answer, StringComparer.Ordinal) || (when.Deviation && Deviates(parent, answer));
    }

    /// <summary>Whether a run is complete: every required item that shows is answered, and every deviation has a note.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="answers">The answers: item key, value and whether a note was given.</param>
    /// <returns>Whether it is complete.</returns>
    public static bool IsComplete(ChecklistDefinition definition, IEnumerable<(string Item, string Value, bool Noted)> answers)
    {
        var given = answers.ToDictionary(a => a.Item, a => a, StringComparer.Ordinal);
        var values = given.ToDictionary(a => a.Key, a => a.Value.Value, StringComparer.Ordinal);
        foreach (var item in Showing(definition, values))
        {
            if (!given.TryGetValue(item.Key, out var answer))
            {
                if (!item.Optional)
                    return false;
                continue;
            }
            if (Deviates(item, answer.Value) && !answer.Noted)
                return false;
        }
        return true;
    }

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

    private static IEnumerable<Item> Showing(Item item, IReadOnlyDictionary<string, string> answers) =>
        [item, .. item.Children.Where(c => Shows(item, c, answers)).SelectMany(c => Showing(c, answers))];
}
