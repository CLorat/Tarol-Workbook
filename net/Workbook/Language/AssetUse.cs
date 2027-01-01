using System.Globalization;

namespace Workbook.Language;

/// <summary>
/// That a checklist is about an asset (<c>Asset is Trailer</c>, decision W-50): the worker chooses it at the start and sees what is
/// known about it (<c>Asset is Trailer, show Mileage / Remarks</c> narrows that).
/// </summary>
/// <param name="Type">The name of the asset's type, as written.</param>
/// <param name="Show">The fields it shows, by their label or key; <see langword="null"/>: every one that is filled in.</param>
/// <param name="Known">What was known when the run started; <see langword="null"/> in a checklist (the asset changes).</param>
public sealed record AssetUse(string Type, IReadOnlyList<string>? Show = null, IReadOnlyList<KnownValue>? Known = null)
{
    /// <summary>The field a checklist names: the one with that label (case is ignored), else the one with the key a label gives, which
    /// stays when an admin words the label anew.</summary>
    /// <param name="fields">The type's fields.</param>
    /// <param name="name">The name as written.</param>
    /// <returns>The field, or <see langword="null"/>.</returns>
    public static AssetField? Find(IReadOnlyList<AssetField> fields, string name)
    {
        ArgumentNullException.ThrowIfNull(fields);
        // a field in use before a retired one with the same label
        return fields.OrderBy(f => f.Retired).FirstOrDefault(f => f.Label.Value.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? fields.FirstOrDefault(f => f.Key.Value == ChecklistParser.KeyOf(name));
    }

    /// <summary>It with what is known about an asset now: a field it names shows also when it is empty, the others only when filled in.</summary>
    /// <param name="fields">The type's fields.</param>
    /// <param name="values">What is filled in.</param>
    /// <returns>The same, with <see cref="Known"/>.</returns>
    public AssetUse With(IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var shown = Show is { } names
            ? names.Select(n => Find(fields, n)).OfType<AssetField>()
            : fields.Where(f => !f.Retired && values.Any(v => v.Field == f.Key));
        return this with
        {
            Known = [.. shown.Select(f => new KnownValue(f.Label.Value, f.Kind, values.FirstOrDefault(v => v.Field == f.Key) is { } value ? Content(value) : null,
                f.Unit.TryGetValue(out FieldUnit unit) ? unit.Value : null))],
        };
    }

    // as a checklist's answers are written: 120500, 7.5, 2027-05-31, yes
    private static string? Content(FieldValue value) =>
        value.Text.TryGetValue(out string? text) ? text
        : value.Number.TryGetValue(out decimal number) ? number.ToString("0.############################", CultureInfo.InvariantCulture)
        : value.Date.TryGetValue(out DateOnly date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : value.Flag.TryGetValue(out bool flag) ? (flag ? "yes" : "no") : null;
}

/// <summary>One thing that was known about the asset when the run started.</summary>
/// <param name="Label">The field's label then.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="Value">The value, written as an answer is (<c>120500</c>, <c>2027-05-31</c>, <c>yes</c>); <see langword="null"/>: not filled in.</param>
/// <param name="Unit">A number's unit.</param>
public sealed record KnownValue(string Label, FieldKind Kind, string? Value, string? Unit = null)
{
    /// <summary>The value as a person reads it: <c>120,500 km</c>, <c>Yes</c>, <c>not filled in</c>.</summary>
    [JsonIgnore]
    public string Shown => Value is null ? "not filled in" : Kind switch
    {
        FieldKind.YesNo => Value == "yes" ? "Yes" : "No",
        FieldKind.WholeNumber or FieldKind.DecimalNumber =>
            decimal.Parse(Value, CultureInfo.InvariantCulture).ToString("#,0.############################", CultureInfo.InvariantCulture) + (Unit is null ? "" : " " + Unit),
        _ => Value,
    };
}
