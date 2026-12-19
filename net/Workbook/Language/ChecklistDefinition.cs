using System.Text.Json;

namespace Workbook.Language;

/// <summary>
/// A published checklist as the runner, the completion check and the PDF read it: its sections and their items. The parser
/// (<see cref="ChecklistParser"/>) writes it from a checklist's text; a run keeps a copy as JSON
/// (<see cref="ToJson"/>, <see cref="FromJson"/>), so it reads the same whatever the checklist becomes.
/// </summary>
/// <param name="Sections">The sections, in order.</param>
public sealed record ChecklistDefinition(IReadOnlyList<Section> Sections)
{
    /// <summary>The definition as JSON (camelCase), as a run stores it.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, ChecklistJson.Default.ChecklistDefinition);

    /// <summary>Reads a definition from JSON written by <see cref="ToJson"/>; an empty text is an empty checklist.</summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The definition.</returns>
    public static ChecklistDefinition FromJson(string json) =>
        string.IsNullOrWhiteSpace(json)
            ? new ChecklistDefinition([])
            : JsonSerializer.Deserialize(json, ChecklistJson.Default.ChecklistDefinition) ?? new ChecklistDefinition([]);

    /// <summary>Every item, depth first: an item, then the items its conditions show.</summary>
    /// <returns>The items.</returns>
    public IEnumerable<Item> AllItems() => Sections.SelectMany(s => s.Items.SelectMany(Flatten));

    /// <summary>The item with the key, or <see langword="null"/>.</summary>
    /// <param name="key">The item's key.</param>
    /// <returns>The item.</returns>
    public Item? Find(string key) => AllItems().FirstOrDefault(i => i.Key == key);

    private static IEnumerable<Item> Flatten(Item item) => [item, .. item.Children.SelectMany(Flatten)];
}

/// <summary>A heading and the items below it.</summary>
/// <param name="Title">The heading, or empty for items before the first heading.</param>
/// <param name="Text">The text under the heading before the first item, or <see langword="null"/>.</param>
/// <param name="Items">The items.</param>
public sealed record Section(string Title, string? Text, IReadOnlyList<Item> Items);

/// <summary>What an item asks for.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ItemKind>))]
public enum ItemKind
{
    /// <summary>A tick: the answer is <c>done</c>.</summary>
    Check,

    /// <summary><c>yes</c> or <c>no</c>.</summary>
    YesNo,

    /// <summary>A number, with a unit and a range.</summary>
    Number,

    /// <summary>A whole number from 0, with a range.</summary>
    Count,

    /// <summary>A text.</summary>
    Text,

    /// <summary>A day, <c>yyyy-mm-dd</c>.</summary>
    Date,

    /// <summary>One of the options.</summary>
    OneOf,

    /// <summary>Some of the options, one per line.</summary>
    ManyOf,
}

/// <summary>One line of a checklist a worker answers.</summary>
/// <param name="Key">The item's key: unique in the checklist, kept across versions while the label stays (or set with <c>#key</c>).</param>
/// <param name="Label">What the worker reads.</param>
/// <param name="Kind">What it asks for.</param>
/// <param name="Unit">A number's unit, or <see langword="null"/>.</param>
/// <param name="Min">The lowest expected number or count, or <see langword="null"/>.</param>
/// <param name="Max">The highest expected number or count, or <see langword="null"/>.</param>
/// <param name="Options">A choice's options; empty otherwise.</param>
/// <param name="Expect">The expected answers of a yes/no or a choice; another answer is a deviation. Empty: none expected.</param>
/// <param name="Optional">Whether the item may stay unanswered.</param>
/// <param name="Hint">The hint shown with the item, or <see langword="null"/>.</param>
/// <param name="When">For an item a condition shows: when its parent's answer shows it; <see langword="null"/> at the top.</param>
/// <param name="Children">The items its conditions show.</param>
/// <param name="Line">The line of the checklist's text it is written on.</param>
public sealed record Item(
    string Key,
    string Label,
    ItemKind Kind,
    string? Unit,
    decimal? Min,
    decimal? Max,
    IReadOnlyList<string> Options,
    IReadOnlyList<string> Expect,
    bool Optional,
    string? Hint,
    Condition? When,
    IReadOnlyList<Item> Children,
    int Line);

/// <summary>When an item shows: its parent's answer is one of <paramref name="Values"/>, or it is a deviation.</summary>
/// <param name="Values">The parent's answers that show the item.</param>
/// <param name="Deviation">Whether a deviating parent answer shows it.</param>
public sealed record Condition(IReadOnlyList<string> Values, bool Deviation);

/// <summary>The JSON of a definition: camelCase, no reflection (Native AOT).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ChecklistDefinition))]
[JsonSerializable(typeof(ParseResult))]
public sealed partial class ChecklistJson : JsonSerializerContext;
