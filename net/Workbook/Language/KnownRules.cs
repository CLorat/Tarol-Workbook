using System.Globalization;

namespace Workbook.Language;

/// <summary>How an answer is expected to compare with what is known about the asset.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<KnownRelation>))]
public enum KnownRelation
{
    /// <summary>Not less, or not earlier: <c>at least Mileage</c>.</summary>
    AtLeast,

    /// <summary>Not more, or not later: <c>at most Mileage + 5000</c>.</summary>
    AtMost,

    /// <summary>The same: <c>same as known Licence plate</c>.</summary>
    Same,
}

/// <summary>That an answer is expected to fit what is known about the asset (W-53); another one is a deviation.</summary>
/// <param name="Relation">How it compares.</param>
/// <param name="Field">The field of the asset, as written.</param>
/// <param name="By">What is added to the known value: of its unit, or days for a date.</param>
public sealed record KnownRule(KnownRelation Relation, string Field, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] decimal By = 0);

/// <summary>
/// Turns what a checklist expects of the known facts into the ranges, answers and formats questions have anyway, when a run starts
/// (W-53). So the phone, working offline, the completion and the PDF have no rules of their own, and the report says later what was
/// expected then.
/// </summary>
public static class KnownRules
{
    /// <summary>The definition with the known values in place of the fields' names. A field that is empty or no longer used expects nothing.</summary>
    /// <param name="definition">The checklist's definition.</param>
    /// <param name="fields">The type's fields.</param>
    /// <param name="values">What is known about the asset.</param>
    /// <returns>The definition a run keeps.</returns>
    public static ChecklistDefinition Write(ChecklistDefinition definition, IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> values)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(values);
        Item In(Item item)
        {
            var next = item with { Compare = null, Children = [.. item.Children.Select(In)] };
            foreach (var rule in item.Compare ?? [])
            {
                if (AssetUse.Find(fields, rule.Field) is { Retired: false } field && AssetUse.Fits(item.Kind, field.Kind)
                    && values.FirstOrDefault(v => v.Field == field.Key) is { } value)
                    next = Expect(next, rule, value);
            }
            return item.Updates is { } name && AssetUse.Find(fields, name) is { Retired: false } updated ? AsItsField(next, updated) : next;
        }
        return definition with { Sections = [.. definition.Sections.Select(s => s with { Items = [.. s.Items.Select(In)] })] };
    }

    private static Item Expect(Item item, KnownRule rule, FieldValue value)
    {
        var low = rule.Relation != KnownRelation.AtMost;
        var high = rule.Relation != KnownRelation.AtLeast;
        if (value.Number.TryGetValue(out decimal number))
            return item with { Min = low ? number + rule.By : item.Min, Max = high ? number + rule.By : item.Max };
        if (value.Date.TryGetValue(out DateOnly date))
        {
            // days beyond the calendar expect nothing
            var day = ChecklistAnswers.DayBound("today" + rule.By.ToString("+0;-0;+0", CultureInfo.InvariantCulture), date)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return item with { From = low ? day : item.From, To = high ? day : item.To };
        }
        if (value.Flag.TryGetValue(out bool flag))
            return item with { Expect = [flag ? "yes" : "no"] };
        var text = value.Text.GetValueOrDefault("");
        return item.Kind == ItemKind.OneOf
            ? item with { Expect = [item.Options.FirstOrDefault(o => o.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? text] }
            : item with { Format = new Format(FormatKind.Exactly, [text], TextChecks.ExactPattern(text), null, true) };
    }

    // an answer that updates a field is expected to be what the field takes, where the question says nothing itself: the worker reads it
    // now, not the office later
    private static Item AsItsField(Item item, AssetField field) => item.Kind switch
    {
        ItemKind.Number or ItemKind.Count => item with
        {
            Min = item.Min ?? (field.Min.TryGetValue(out decimal min) ? min : null),
            Max = item.Max ?? (field.Max.TryGetValue(out decimal max) ? max : null),
        },
        ItemKind.Text or ItemKind.Scan when item.Format is null && AssetFields.FormatOf(field) is { } format => item with { Format = format },
        _ => item,
    };
}
