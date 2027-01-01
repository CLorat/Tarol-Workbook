using System.Globalization;

namespace Workbook.Language;

/// <summary>
/// That a checklist is about an asset (<c>Asset is Trailer</c>, decision W-50): the worker chooses it at the start and sees what is
/// known about it (<c>Asset is Trailer, show Mileage / Remarks</c> narrows that).
/// </summary>
/// <param name="Type">The name of the asset's type, as written.</param>
/// <param name="Show">The fields it shows, by their label or key; <see langword="null"/>: every one that is filled in.</param>
/// <param name="Updates">The fields its answers update when it is completed (W-51), found when the run started; <see langword="null"/> in a
/// checklist.</param>
/// <param name="Known">What was known when the run started; <see langword="null"/> in a checklist (the asset changes).</param>
public sealed record AssetUse(string Type, IReadOnlyList<string>? Show = null, IReadOnlyList<KnownValue>? Known = null,
    IReadOnlyList<FieldUpdate>? Updates = null)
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

    /// <summary>Whether a question's answer can be the value of a field: fixed for good, as a field's kind never changes.</summary>
    /// <param name="question">What the question asks for.</param>
    /// <param name="field">What the field holds.</param>
    /// <returns>Whether it fits.</returns>
    public static bool Fits(ItemKind question, FieldKind field) => field switch
    {
        FieldKind.YesNo => question == ItemKind.YesNo,
        FieldKind.WholeNumber or FieldKind.DecimalNumber => question is ItemKind.Number or ItemKind.Count,
        FieldKind.CalendarDate => question == ItemKind.Date,
        FieldKind.Choice => question == ItemKind.OneOf,
        _ => question is ItemKind.Text or ItemKind.Scan or ItemKind.OneOf,
    };

    /// <summary>
    /// What the answers say about the asset (W-51): a question that no longer shows or has no answer says nothing. A choice is written as
    /// the field writes it; one the field doesn't have is kept as answered, and the asset shows it as something to do.
    /// </summary>
    /// <param name="definition">The run's definition.</param>
    /// <param name="answers">The run's answers by key.</param>
    /// <returns>The values, in the order of the questions.</returns>
    public static IReadOnlyList<FieldValue> FoundOut(ChecklistDefinition definition, IReadOnlyDictionary<string, string> answers)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(answers);
        if (definition.Asset?.Updates is not { Count: > 0 } updates)
            return [];
        var found = new List<FieldValue>();
        foreach (var asked in ChecklistAnswers.Showing(definition, answers))
        {
            if (updates.FirstOrDefault(u => u.Item == asked.Key) is { } update && answers.TryGetValue(asked.Key, out var answer))
                found.Add(ValueOf(update, answer));
        }
        return found;
    }

    private static FieldValue ValueOf(FieldUpdate update, string answer)
    {
        var key = FieldKey.Create(update.Field).GetValueOrThrow();
        var value = new FieldValue(key, Option.None, Option.None, Option.None, Option.None);
        return update.Kind switch
        {
            FieldKind.YesNo => value with { Flag = answer == "yes" },
            FieldKind.WholeNumber or FieldKind.DecimalNumber => value with { Number = decimal.Parse(answer, CultureInfo.InvariantCulture) },
            FieldKind.CalendarDate => value with { Date = DateOnly.ParseExact(answer, "yyyy-MM-dd", CultureInfo.InvariantCulture) },
            FieldKind.Choice => value with { Text = update.Choices?.FirstOrDefault(c => c.Equals(answer, StringComparison.OrdinalIgnoreCase)) ?? answer },
            // a field's text is one line
            _ => value with { Text = answer.ReplaceLineEndings(" ").Trim() },
        };
    }

    /// <summary>It with what is known about an asset now: a field it names shows also when it is empty, the others only when filled in.</summary>
    /// <param name="fields">The type's fields.</param>
    /// <param name="values">What is filled in.</param>
    /// <param name="questions">The checklist's questions.</param>
    /// <param name="damages">The asset's damages: the open ones show here when the checklist doesn't ask about them (W-52), whatever it
    /// names after <c>show</c>, as nobody should hand over a trailer without knowing.</param>
    /// <returns>The same, with <see cref="Known"/> and <see cref="Updates"/>.</returns>
    public AssetUse With(IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> values, IEnumerable<Item>? questions = null,
        IReadOnlyList<Damage>? damages = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        var shown = Show is { } names
            ? names.Select(n => Find(fields, n)).OfType<AssetField>()
            : fields.Where(f => !f.Retired && values.Any(v => v.Field == f.Key));
        IReadOnlyList<Item> asked = [.. questions ?? []];
        // a field no longer used is updated by nothing, and stops no checklist that still names it
        IReadOnlyList<FieldUpdate> updates = [.. asked.Where(q => q.Updates is not null)
                .Select(q => (q.Key, Field: Find(fields, q.Updates!))).Where(u => u.Field is { Retired: false })
                .Select(u => new FieldUpdate(u.Key, u.Field!.Key.Value, u.Field.Label.Value, u.Field.Kind,
                    u.Field.Unit.TryGetValue(out FieldUnit unit) ? unit.Value : null, u.Field.Choices.Count > 0 ? [.. u.Field.Choices.Select(c => c.Value)] : null))];
        var open = asked.Any(q => q.Kind == ItemKind.Damages) ? [] : (damages ?? []).Where(d => !d.Repaired);
        return this with
        {
            Updates = updates.Count > 0 ? updates : null,
            Known = [.. shown.Select(f => new KnownValue(f.Label.Value, f.Kind, values.FirstOrDefault(v => v.Field == f.Key) is { } value ? Content(value) : null,
                f.Unit.TryGetValue(out FieldUnit unit) ? unit.Value : null)),
                .. open.Select(d => new KnownValue($"Damage {d.Number.ToString(CultureInfo.InvariantCulture)}", FieldKind.FreeText, d.What))],
        };
    }

    /// <summary>What the completed checklist changed on the asset, as the report and the phone write it.</summary>
    /// <param name="found">The values the run found out.</param>
    /// <returns>The values with their fields' labels.</returns>
    public IReadOnlyList<KnownValue> Changed(IReadOnlyList<FieldValue> found) =>
        [.. from value in found
            join update in Updates ?? [] on value.Field.Value equals update.Field
            select new KnownValue(update.Label, update.Kind, Content(value), update.Unit)];

    // as a checklist's answers are written: 120500, 7.5, 2027-05-31, yes
    private static string? Content(FieldValue value) =>
        value.Text.TryGetValue(out string? text) ? text
        : value.Number.TryGetValue(out decimal number) ? number.ToString("0.############################", CultureInfo.InvariantCulture)
        : value.Date.TryGetValue(out DateOnly date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : value.Flag.TryGetValue(out bool flag) ? (flag ? "yes" : "no") : null;
}

/// <summary>An answer that updates a field of the asset when the checklist is completed (W-51).</summary>
/// <param name="Item">The question's key.</param>
/// <param name="Field">The field's key.</param>
/// <param name="Label">The field's label when the run started.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="Unit">A number's unit.</param>
/// <param name="Choices">A choice's entries.</param>
public sealed record FieldUpdate(string Item, string Field, string Label, FieldKind Kind, string? Unit = null, IReadOnlyList<string>? Choices = null);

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
