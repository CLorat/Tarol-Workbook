using Workbook.Language;

namespace Workbook;

// The holes the model leaves to code (`tarol generate` lists them): the checklist language decides.

public static partial class WorkbookRules
{
    // an item's answer key: its key, with the repeats' instances before it (pallet.3.label; ChecklistAnswers.Resolve)
    // a checklist that says nothing (or was never published) takes any reference
    public static partial bool ReferenceFits(string definition, Reference reference) =>
        definition.Length == 0 || ChecklistDefinition.FromJson(definition).Reference is not { } wanted
        || ChecklistAnswers.Fits(wanted, reference.Value);

    // the value lists (W-27): their text is checked on saving, a run copies the values it needs when it starts
    public static partial bool ListsValid(ValueListsSource source) => ValueListsText.Read(source.Value).Mistake is null;

    public static partial string ListNames(ValueListsSource source) => string.Join(", ", ValueListsText.Read(source.Value).Lists.Select(l => l.Name));

    public static partial int ListCount(ValueListsSource source) => ValueListsText.Read(source.Value).Lists.Count;

    public static partial int ValueCount(ValueListsSource source) => ValueListsText.Read(source.Value).Lists.Sum(l => l.Values.Count);

    public static partial bool ListsKnown(string definition, ValueListsSource lists) =>
        definition.Length == 0 || ValueListsText.Missing(ChecklistDefinition.FromJson(definition), lists.Value).Count == 0;

    public static partial string WithLists(string definition, ValueListsSource lists) =>
        definition.Length == 0 ? definition : ValueListsText.WithValues(ChecklistDefinition.FromJson(definition), lists.Value).ToJson();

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
}

public partial class Checklist
{
    /// <summary>
    /// Publishes the draft as the next version when the checklist language reads it without a mistake: the definition the
    /// runner reads, the number of items, the time. A retired checklist is refused (the model's frozen state), and so is a draft
    /// that is the published version already.
    /// </summary>
    /// <param name="now">The time.</param>
    /// <returns>The result.</returns>
    public partial Result PublishChecklist(DateTimeOffset now)
    {
        if (State == ChecklistState.Retired)
            return Error.Conflict(ChecklistErrors.ChecklistRetired);
        if (PublishedSource.TryGetValue(out ChecklistSource published) && published == Draft)
            return Error.Conflict(ChecklistErrors.NothingToPublish);
        var parsed = ChecklistParser.Parse(Draft.Value);
        if (parsed.Definition is not { } definition)
            return Error.UnprocessableEntity(ChecklistErrors.DraftInvalid);
        return Raise(new Published(CurrentVersion + 1, Option.Some(Draft), definition.ToJson(), parsed.ItemCount, Option.Some(now)));
    }
}
