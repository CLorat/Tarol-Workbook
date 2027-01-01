using Workbook.Language;

namespace Workbook;

// The holes the model leaves to code (`tarol generate` lists them): the checklist language decides.

public static partial class WorkbookRules
{
    // the draft as the checklist language reads it, once per publish (the model's let): the definition's JSON, none with mistakes
    public static partial ParsedDraft ParseDraft(ChecklistSource draft)
    {
        var parsed = ChecklistParser.Parse(draft.Value);
        return new ParsedDraft(parsed.Definition is { } definition ? Option.Some(definition.ToJson()) : Option.None, parsed.ItemCount);
    }

    // an item's answer key: its key, with the repeats' instances before it (pallet.3.label; ChecklistAnswers.Resolve)
    // a checklist that says nothing (or was never published) takes any reference
    public static partial bool ReferenceFits(string definition, Reference reference) =>
        definition.Length == 0 || ChecklistDefinition.FromJson(definition).Reference is not { } wanted
        || ChecklistAnswers.Fits(wanted, reference.Value);

    // the value lists (W-27): their text is checked on saving, a run copies the values it needs when it starts
    public static partial ListsRead ReadLists(ValueListsSource source)
    {
        var read = ValueListsText.Read(source.Value);
        return new ListsRead(read.Mistake is null, string.Join(", ", read.Lists.Select(l => l.Name)), read.Lists.Count, read.Lists.Sum(l => l.Values.Count));
    }

    public static partial bool ListsKnown(string definition, ValueListsSource lists) =>
        definition.Length == 0 || ValueListsText.Missing(ChecklistDefinition.FromJson(definition), lists.Value).Count == 0;

    public static partial string WithLists(string definition, ValueListsSource lists) =>
        definition.Length == 0 ? definition : ValueListsText.WithValues(ChecklistDefinition.FromJson(definition), lists.Value).ToJson();

    // the asset a checklist is about (W-50): chosen at the start, with what is known about it copied in
    public static partial bool AsksForAsset(string definition) => ChecklistDefinition.FromJson(definition).Asset is not null;

    public static partial bool IsAbout(string definition, AssetTypeName type) =>
        ChecklistDefinition.FromJson(definition).Asset is { } asset && asset.Type.Equals(type.Value, StringComparison.OrdinalIgnoreCase);

    public static partial bool ShowsFieldsOf(string definition, IReadOnlyList<AssetField> fields) =>
        ChecklistDefinition.FromJson(definition) is var read
        && (read.Asset?.Show ?? []).Concat(read.AllItems().SelectMany(Named)).All(s => AssetUse.Find(fields, s) is not null);

    public static partial bool UpdatesFit(string definition, IReadOnlyList<AssetField> fields) =>
        ChecklistDefinition.FromJson(definition).AllItems().All(i => Named(i).All(name => AssetUse.Find(fields, name) is not { } field || AssetUse.Fits(i.Kind, field.Kind)));

    // the asset's fields a question names: the one it updates and the ones it is compared with
    private static IEnumerable<string> Named(Item item) => (item.Compare ?? []).Select(r => r.Field).Concat(item.Updates is { } updates ? [updates] : []);

    public static partial IReadOnlyList<FieldValue> FoundOut(string definition, IReadOnlyList<Answer> answers) =>
        AssetUse.FoundOut(ChecklistDefinition.FromJson(definition), answers.ToDictionary(a => a.Item.Value, a => a.Value.Value, StringComparer.Ordinal));

    // the asset's damages (W-52)
    public static partial IReadOnlyList<DamageFound> DamagesFound(string definition, IReadOnlyList<Answer> answers, IReadOnlyList<PhotoOf> photos) =>
        DamageQuestions.Found(ChecklistDefinition.FromJson(definition), answers.ToDictionary(a => a.Item.Value, StringComparer.Ordinal), photos);

    public static partial DamagesRead DamagesAfter(IReadOnlyList<Damage> damages, IReadOnlyList<DamageFound> found, DateTimeOffset at, Id<Run> run, Reference reference) =>
        AssetDamages.After(damages, found, at, run, reference);

    public static partial DamagesRead WithDamage(IReadOnlyList<Damage> damages, DamageText what, DateTimeOffset at) => AssetDamages.With(damages, what.Value, at);

    public static partial DamagesRead DescribedDamage(IReadOnlyList<Damage> damages, int number, DamageText what) =>
        AssetDamages.Changed(damages, number, AssetAction.DamageCorrected, d => d with { What = what.Value });

    public static partial DamagesRead TurnedDamage(IReadOnlyList<Damage> damages, int number, bool repaired) =>
        AssetDamages.Changed(damages, number, repaired ? AssetAction.DamageRepaired : AssetAction.DamageReopened, d => d with { Repaired = repaired });

    public static partial ValuesRead LaidOver(IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> found) => AssetFields.LaidOver(stored, found);

    public static partial string WithAsset(string definition, IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> values, IReadOnlyList<Damage> damages)
    {
        var read = ChecklistDefinition.FromJson(definition);
        return read.Asset is { } asset
            ? (DamageQuestions.Write(KnownRules.Write(read, fields, values), damages) with { Asset = asset.With(fields, values, read.AllItems(), damages) }).ToJson() : definition;
    }

    public static partial bool HasItem(string definition, ItemKey item) =>
        ChecklistAnswers.Resolve(ChecklistDefinition.FromJson(definition), item.Value) is not null;

    public static partial bool Fits(string definition, ItemKey item, AnswerValue value) =>
        ChecklistAnswers.Resolve(ChecklistDefinition.FromJson(definition), item.Value) is { } found && ChecklistAnswers.Fits(found, value.Value);

    public static partial bool Deviates(string definition, IReadOnlyList<Answer> answers, DateTimeOffset startedAt, ItemKey item, AnswerValue value) =>
        ChecklistAnswers.Deviates(ChecklistDefinition.FromJson(definition), answers.Select(a => KeyValuePair.Create(a.Item.Value, a.Value.Value)),
            item.Value, value.Value, ChecklistAnswers.DayOf(startedAt));

    public static partial bool IsComplete(string definition, IReadOnlyList<Answer> answers, IReadOnlyList<PhotoOf> photos, DateTimeOffset startedAt) =>
        ChecklistAnswers.IsComplete(ChecklistDefinition.FromJson(definition),
            answers.Select(a => (a.Item.Value, a.Value.Value, a.Note.IsSome)), photos.Select(p => p.Item.Value), ChecklistAnswers.DayOf(startedAt));

    // the same value and note at that key again: a retry
    public static partial bool Repeats(IReadOnlyList<Answer> answers, ItemKey item, AnswerValue value, Option<Note> note) =>
        answers.Any(a => a.Item == item && a.Value == value && a.Note == note);

    public static partial bool Overwrites(string definition, IReadOnlyList<Answer> answers, ItemKey item, AnswerValue value, Option<Note> note) =>
        ChecklistAnswers.Overwrites(ChecklistDefinition.FromJson(definition),
            answers.FirstOrDefault(a => a.Item == item) is { } saved ? (saved.Value.Value, NoteOf(saved.Note)) : null,
            item.Value, value.Value, NoteOf(note));

    public static partial Option<ItemKey> ItemOf(IReadOnlyList<PhotoOf> photos, Id<RunPhoto> photo) =>
        photos.FirstOrDefault(p => p.Photo == photo) is { } of ? Option.Some(of.Item) : Option.None;

    private static string? NoteOf(Option<Note> note) => note.TryGetValue(out Note given) ? given.Value : null;

    // a photo question at that answer key, below its most photos
    public static partial bool TakesPhoto(string definition, ItemKey item, IReadOnlyList<PhotoOf> photos) =>
        ChecklistAnswers.TakesPhoto(ChecklistDefinition.FromJson(definition), item.Value, photos.Select(p => p.Item.Value));

    // an asset's values against the fields an admin defined for its type (W-49)
    public static partial bool ReadablePattern(FieldPattern pattern) => TextChecks.PatternMistake(pattern.Value) is null;

    public static partial ValuesRead ReadValues(IReadOnlyList<AssetField> fields, IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> sent) =>
        AssetFields.Read(fields, stored, sent);

    public static partial bool Holds(IReadOnlyList<FieldValue> stored, IReadOnlyList<FieldValue> sent) => AssetFields.Holds(stored, sent);

    // the test runs (W-45): everybody in the run's trail tested, not only who started or completed it
    public static partial IReadOnlyList<string> TestersOf(IReadOnlyList<TrailEntry> trail, string completedBy) =>
        [.. trail.Select(t => t.By.GetValueOrDefault("")).Append(completedBy).Where(b => b.Length > 0).Distinct(StringComparer.Ordinal)];

    public static partial bool Tested(IReadOnlyList<TestRun> testRuns, string person) =>
        testRuns.Any(t => t.Testers.Contains(person, StringComparer.Ordinal));

    public static partial bool SameRuns(IReadOnlyList<TestRun> testRuns, IReadOnlyList<Id<Run>> seen) =>
        testRuns.Select(t => t.Run).ToHashSet().SetEquals(seen);
}
