using System.Text.Json;

namespace Workbook.Language;

/// <summary>
/// A published checklist as the runner, the completion check and the PDF read it: its sections and their items. The parser
/// (<see cref="ChecklistParser"/>) writes it from a checklist's text; a run keeps a copy as JSON
/// (<see cref="ToJson"/>, <see cref="FromJson"/>), so it reads the same whatever the checklist becomes.
/// </summary>
/// <param name="Sections">The sections, in order.</param>
/// <param name="Reference">What the delivery's reference on the start form looks like (<c>Reference is like "LS-99999"</c>):
/// a text or a scan with its checks; <see langword="null"/>: any reference.</param>
/// <param name="Summary">What the report calculates at its top (<c>Summary:</c>, W-44); <see langword="null"/>: nothing.</param>
/// <param name="Asset">The asset it is about (<c>Asset is Trailer</c>, W-50); <see langword="null"/>: none.</param>
public sealed record ChecklistDefinition(IReadOnlyList<Section> Sections, Item? Reference = null, IReadOnlyList<SummaryLine>? Summary = null, AssetUse? Asset = null)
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

/// <summary>What a line of the summary calculates.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Measure>))]
public enum Measure
{
    /// <summary>How many answers deviate.</summary>
    Deviations,

    /// <summary>How many answers a question has, how many photos, or how many instances a For each.</summary>
    Count,

    /// <summary>A number's or a count's answers added up.</summary>
    Sum,

    /// <summary>Their average.</summary>
    Average,

    /// <summary>The lowest of them.</summary>
    Lowest,

    /// <summary>The highest of them.</summary>
    Highest,

    /// <summary>The time between two answers; in a For each, one per instance.</summary>
    Time,

    /// <summary>The instances' times added up.</summary>
    TotalTime,

    /// <summary>Their average.</summary>
    AverageTime,

    /// <summary>The shortest of them.</summary>
    ShortestTime,

    /// <summary>The longest of them.</summary>
    LongestTime,
}

/// <summary>A line of the summary: <c>Total weight: sum of Weight</c>, <c>Dock to rack: time from Dock scan to Rack scan</c>.</summary>
/// <param name="Label">What the reader sees before the value.</param>
/// <param name="Measure">What it calculates.</param>
/// <param name="Of">The key of the question (or the For each, for <see cref="Measure.Count"/>); a time's first question;
/// <see langword="null"/> for <see cref="Measure.Deviations"/>.</param>
/// <param name="To">The key of a time's second question.</param>
/// <param name="Line">The line of the checklist's text it is written on.</param>
public sealed record SummaryLine(string Label, Measure Measure, string? Of, string? To, int Line);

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

    /// <summary>The asset's damages (<c>Damage: damages</c>, W-52): in a run, the questions of <see cref="DamageQuestions"/> stand in its place.</summary>
    Damages,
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

/// <summary>How a scanned code holds the values a split reads.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SplitFormat>))]
public enum SplitFormat
{
    /// <summary>Parts in order, cut at a separator (<c>340…17;CH-4711;270331</c>).</summary>
    Separated,

    /// <summary>Named values, cut at a separator, each name and value joined by another (<c>NVE=340…17;CH=4711</c>).</summary>
    Pairs,

    /// <summary>GS1 application identifiers: <c>(00)…(10)…</c>, raw with FNC1/GS, or a GS1 Digital Link URL.</summary>
    Gs1,

    /// <summary>ANSI MH10.8.2 data identifiers (ISO/IEC 15434, VDA and Odette labels): <c>1T4711</c>, <c>Q24</c>, separated by GS.</summary>
    DataIdentifiers,

    /// <summary>A JSON object's properties (<c>{"sscc": "340…17"}</c>), a dotted path for a nested one.</summary>
    Json,

    /// <summary>A URL's query parameters (<c>https://…?lot=4711</c>).</summary>
    Url,

    /// <summary>Fixed positions: characters from and to, counted from 1.</summary>
    Positions,
}

/// <summary>A value a split reads and the question it answers.</summary>
/// <param name="Key">The question's key; <see langword="null"/> for a part left out (<c>-</c>).</param>
/// <param name="Tag">
/// Where the value is: a GS1 AI (<c>10</c>, <c>310n</c>), a data identifier (<c>1T</c>), a name (<c>NVE</c>), a JSON path, a
/// URL parameter, or positions (<c>19-28</c>, <c>29-</c>); <see langword="null"/> for <see cref="SplitFormat.Separated"/>.
/// </param>
public sealed record SplitPart(string? Key, string? Tag = null);

/// <summary>
/// How a scan fills other questions (<c>split by ";" into SSCC / Batch / Best before</c>, <c>split GS1 into SSCC (00) /
/// Batch (10)</c>): the values it reads answer the questions, in the scan's own instance of a repeat. A value it doesn't name
/// is left out.
/// </summary>
/// <param name="Format">How the code holds its values.</param>
/// <param name="Into">The values it reads, in order.</param>
/// <param name="Separator">What separates the parts (<see cref="SplitFormat.Separated"/>, <see cref="SplitFormat.Pairs"/>).</param>
/// <param name="Pair">What joins a name and its value (<see cref="SplitFormat.Pairs"/>).</param>
/// <param name="Rest">For <see cref="SplitFormat.Separated"/>: whether the code may have more parts, left out (<c>/ ...</c>).</param>
public sealed record Split(SplitFormat Format, IReadOnlyList<SplitPart> Into, string? Separator = null, string? Pair = null, bool Rest = false)
{
    /// <summary>Whether its values are named by a tag (all but <see cref="SplitFormat.Separated"/>).</summary>
    [JsonIgnore]
    public bool Tagged => Format != SplitFormat.Separated;
}

/// <summary>How a format is written.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FormatKind>))]
public enum FormatKind
{
    /// <summary>Masks: <c>like "AA-9999" / "AAA-999"</c>.</summary>
    Like,

    /// <summary>A regular expression: <c>pattern "LS-\d{5}" ("LS- and five digits")</c>.</summary>
    Pattern,

    /// <summary>Exactly this text, which is known about the asset (<c>same as known Licence plate</c>, W-53); only in a run.</summary>
    Exactly,
}

/// <summary>The format a text's or a scan's answer has (refused otherwise) or is expected to have (a deviation otherwise).</summary>
/// <param name="Kind">How it is written.</param>
/// <param name="Written">The masks, or the one pattern, as written.</param>
/// <param name="Pattern">The regular expression both sides match, whole and case ignored (the masks' or the one written).</param>
/// <param name="Description">What the worker reads for a pattern (<c>LS- and five digits</c>); <see langword="null"/>: the masks or the pattern.</param>
/// <param name="Expected">Whether it is only expected: another answer is a deviation, not refused.</param>
public sealed record Format(FormatKind Kind, IReadOnlyList<string> Written, string Pattern, string? Description, bool Expected);

/// <summary>The value list a text or a scan takes its answers from (<c>from Carriers</c>, decision W-27).</summary>
/// <param name="Name">The list's name.</param>
/// <param name="Expected">Whether its values are only expected (<c>expect from Carriers</c>): another answer is a deviation.</param>
/// <param name="Values">The values, copied in when a run starts; <see langword="null"/> in a checklist (the lists change).</param>
public sealed record ValueList(
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Expected = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Values = null);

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
/// <param name="Format">For a text or a scan: the format its answer has (<c>like "AA-9999"</c>) or is expected to have.</param>
/// <param name="Check">For a text or a scan: the check digit its answer carries (<c>gs1</c>, <c>iso6346</c>, <c>iban</c>).</param>
/// <param name="Digits">For a text or a scan: whether its answer is digits only.</param>
/// <param name="Capitals">For a text or a scan: whether its answer is in capitals (the phone writes it so).</param>
/// <param name="From">For a date: the earliest expected day, <c>today</c>, <c>today+14</c>, <c>today-1</c> (the run's day) or
/// <c>2026-01-31</c>; an earlier one is a deviation.</param>
/// <param name="To">For a date: the latest expected day, written like <paramref name="From"/>.</param>
/// <param name="SameAs">The key of the question whose answer this one is expected to be (in the same instance when both are in
/// a For each); another answer is a deviation.</param>
/// <param name="AcrossRuns">Whether no other run of the checklist may have given this answer (<c>unique across runs</c>): the
/// server finds such runs (W-26), the phone warns and asks for a note, the PDF names the run.</param>
/// <param name="List">For a text or a scan: the value list its answers come from, or are expected to (W-27).</param>
/// <param name="Updates">The field of the asset its answer updates when the checklist is completed (<c>updates Mileage</c>, W-51).</param>
/// <param name="Damage">In a run: the known damage it asks about (W-52).</param>
/// <param name="Compare">How its answer is expected to compare with what is known about the asset (<c>at least Mileage</c>, W-53); a run has
/// the values in <paramref name="Min"/>, <paramref name="From"/>, <paramref name="Expect"/> or <paramref name="Format"/> instead.</param>
/// <param name="Unique">
/// Whether its answer differs in every instance of its repeats (<c>SSCC: text, unique</c>): an answer an earlier instance gave
/// already is a deviation, which needs a note.
/// </param>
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
    Split? Split = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Unique = false,
    Format? Format = null,
    string? Check = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Digits = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Capitals = false,
    string? From = null,
    string? To = null,
    string? SameAs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AcrossRuns = false,
    ValueList? List = null,
    string? Updates = null,
    KnownDamage? Damage = null,
    IReadOnlyList<KnownRule>? Compare = null)
{
    /// <summary>Whether a worker answers it: every kind but a group (a repeat answers with its number of rows).</summary>
    [JsonIgnore]
    public bool Answered => Kind is not (ItemKind.Group or ItemKind.Damages) && (Kind != ItemKind.Repeat || Repeat?.Source == RepeatSource.Rows);
}

/// <summary>A damage that was known when the run started.</summary>
/// <param name="Number">Its number on the asset.</param>
/// <param name="Photos">Its photos (RunPhoto), which the worker sees with the question.</param>
public sealed record KnownDamage(int Number, IReadOnlyList<Guid> Photos);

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
