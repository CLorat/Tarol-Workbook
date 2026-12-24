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

    /// <summary>Every item, depth first: an item, then the items its conditions, groups and repeats hold.</summary>
    /// <returns>The items.</returns>
    public IEnumerable<Item> AllItems() => Sections.SelectMany(s => s.Items.SelectMany(Flatten));

    /// <summary>
    /// The repeats around each item, outermost first, by the item's key: empty for an item that is asked once. An answer's key
    /// carries an instance of each (<c>pallet.3.label</c>; <see cref="ChecklistAnswers.KeyIn"/>).
    /// </summary>
    /// <returns>The repeats' keys by item key.</returns>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Scopes()
    {
        var scopes = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var item in Sections.SelectMany(s => s.Items))
            Scope(item, [], scopes);
        return scopes;
    }

    private static void Scope(Item item, IReadOnlyList<string> around, Dictionary<string, IReadOnlyList<string>> scopes)
    {
        scopes[item.Key] = around;
        var inner = item.Kind == ItemKind.Repeat ? [.. around, item.Key] : around;
        foreach (var child in item.Children)
            Scope(child, inner, scopes);
    }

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
/// <param name="When">When the whole section shows: another item's answer (<see cref="Condition.Of"/>); <see langword="null"/>: always.</param>
public sealed record Section(string Title, string? Text, IReadOnlyList<Item> Items, Condition? When = null);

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

    /// <summary>
    /// A code, typed or scanned: a scanner that types (Zebra DataWedge) or the phone's camera. Its
    /// <see cref="Item.Options"/> narrow the camera to barcode formats (<see cref="ScanFormats"/>); empty: any.
    /// </summary>
    Scan,

    /// <summary>A day, <c>yyyy-mm-dd</c>.</summary>
    Date,

    /// <summary>
    /// Photos the worker takes, between <see cref="Item.Min"/> (default 1, none when optional) and <see cref="Item.Max"/>
    /// (default <see cref="ChecklistAnswers.MaxPhotos"/>). They are no answer: each photo is stored on its own (RunPhoto).
    /// </summary>
    Photo,

    /// <summary>One of the options.</summary>
    OneOf,

    /// <summary>Some of the options, one per line.</summary>
    ManyOf,

    /// <summary>No answer: a block of items that shows when its condition holds (<c>If Seal intact is no:</c>).</summary>
    Group,

    /// <summary>
    /// Its items asked once per instance (<c>For each pallet:</c>; <see cref="Item.Repeat"/>). For a repeat whose rows the
    /// worker adds, its own answer is the number of rows.
    /// </summary>
    Repeat,
}

/// <summary>What a repeat's instances follow.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RepeatSource>))]
public enum RepeatSource
{
    /// <summary>A count's answer: instances 1 … n.</summary>
    Count,

    /// <summary>A choice's answer: one instance per chosen option.</summary>
    Choices,

    /// <summary>Rows the worker adds on the phone; the repeat's own answer is their number.</summary>
    Rows,
}

/// <summary>How a repeat is asked.</summary>
/// <param name="Source">What its instances follow.</param>
/// <param name="Of">The count's or the choice's key; <see langword="null"/> for rows.</param>
/// <param name="Noun">What one instance is, as written (<c>pallet</c>): "Pallet 1", "Add pallet".</param>
public sealed record Repeat(RepeatSource Source, string? Of, string Noun);

/// <summary>
/// How a scan fills other questions (<c>split by ";" into SSCC / Batch / Best before</c>): the code is cut at each
/// <paramref name="Separator"/>, and the parts answer the questions in order, in the scan's own instance of a repeat.
/// </summary>
/// <param name="Separator">What the parts are separated by (<c>;</c>).</param>
/// <param name="Into">The key of the question each part answers, in order; <see langword="null"/> for a part left out (<c>-</c>).</param>
public sealed record Split(string Separator, IReadOnlyList<string?> Into);

/// <summary>One line of a checklist a worker answers.</summary>
/// <param name="Key">The item's key: unique in the checklist, kept across versions while the label stays (or set with <c>#key</c>).</param>
/// <param name="Label">What the worker reads.</param>
/// <param name="Kind">What it asks for.</param>
/// <param name="Unit">A number's unit, or <see langword="null"/>.</param>
/// <param name="Min">The lowest expected number or count, or <see langword="null"/>.</param>
/// <param name="Max">The highest expected number or count, or <see langword="null"/>.</param>
/// <param name="Options">A choice's options, or a scan's barcode formats (<c>qr_code</c>); empty otherwise.</param>
/// <param name="Expect">The expected answers of a yes/no or a choice; another answer is a deviation. Empty: none expected.</param>
/// <param name="Optional">Whether the item may stay unanswered.</param>
/// <param name="Hint">The hint shown with the item, or <see langword="null"/>.</param>
/// <param name="When">
/// When the item shows below its parent: the parent's answer, or another item's (<see cref="Condition.Of"/>).
/// <see langword="null"/> at the top, and in a group or a repeat (it shows with them).
/// </param>
/// <param name="Children">The items its conditions show, or a group's or repeat's items.</param>
/// <param name="Line">The line of the checklist's text it is written on.</param>
/// <param name="Repeat">For a <see cref="ItemKind.Repeat"/>: what its instances follow.</param>
/// <param name="Split">For a <see cref="ItemKind.Scan"/>: how one code fills other questions, or <see langword="null"/>.</param>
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
    int Line,
    Repeat? Repeat = null,
    Split? Split = null)
{
    /// <summary>Whether a worker answers it: every kind but a group (a repeat answers with its number of rows).</summary>
    [JsonIgnore]
    public bool Answered => Kind != ItemKind.Group && (Kind != ItemKind.Repeat || Repeat?.Source == RepeatSource.Rows);
}

/// <summary>
/// When an item shows: the answer it looks at (its parent's, or <paramref name="Of"/>'s) is one of <paramref name="Values"/>,
/// in the range, or a deviation; with <paramref name="Not"/>, when it is none of these. An unanswered item meets no condition.
/// </summary>
/// <param name="Values">The answers that show the item (a many-of answer: any of its options).</param>
/// <param name="Deviation">Whether a deviating answer shows it.</param>
/// <param name="Of">The key of the item whose answer it looks at; <see langword="null"/>: the parent's.</param>
/// <param name="Not">Whether it shows when the answer is none of these instead.</param>
/// <param name="Min">For a number or a count: the lowest answer that shows it.</param>
/// <param name="Max">For a number or a count: the highest answer that shows it.</param>
public sealed record Condition(
    IReadOnlyList<string> Values,
    bool Deviation,
    string? Of = null,
    bool Not = false,
    decimal? Min = null,
    decimal? Max = null)
{
    /// <summary>Whether it looks at a number's range.</summary>
    [JsonIgnore]
    public bool Ranged => Min is not null || Max is not null;
}

/// <summary>The JSON of a definition: camelCase, no reflection (Native AOT).</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ChecklistDefinition))]
[JsonSerializable(typeof(ParseResult))]
public sealed partial class ChecklistJson : JsonSerializerContext;
