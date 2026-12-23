using Workbook.Language;

namespace Workbook;

// The holes the model leaves to code (`tarol generate` lists them): the checklist language decides.

public static partial class WorkbookRules
{
    // an item's answer key: its key, with the repeats' instances before it (pallet.3.label; ChecklistAnswers.Resolve)
    public static partial bool HasItem(string definition, ItemKey item) =>
        ChecklistAnswers.Resolve(ChecklistDefinition.FromJson(definition), item.Value) is not null;

    public static partial bool Fits(string definition, ItemKey item, AnswerValue value) =>
        ChecklistAnswers.Resolve(ChecklistDefinition.FromJson(definition), item.Value) is { } found && ChecklistAnswers.Fits(found, value.Value);

    public static partial bool Deviates(string definition, ItemKey item, AnswerValue value) =>
        ChecklistAnswers.Resolve(ChecklistDefinition.FromJson(definition), item.Value) is { } found && ChecklistAnswers.Deviates(found, value.Value);

    public static partial bool IsComplete(string definition, IReadOnlyList<Answer> answers, IReadOnlyList<PhotoOf> photos) =>
        ChecklistAnswers.IsComplete(ChecklistDefinition.FromJson(definition),
            answers.Select(a => (a.Item.Value, a.Value.Value, a.Note.IsSome)), photos.Select(p => p.Item.Value));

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
