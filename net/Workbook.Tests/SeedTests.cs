using System.Text.Json.Nodes;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>
/// The example checklists (seed/checklists.json): every text has no mistake and is in today's format, and every seeded answer
/// names a question of its checklist's last text, with an answer that fits. The host refuses a seed that breaks the model's
/// rules; these tests say which line is wrong before it gets there.
/// </summary>
public sealed class SeedTests
{
    private static readonly JsonArray Steps = (JsonArray)JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "seed", "checklists.json")))!["steps"]!;

    public static TheoryData<string> Drafts() =>
        [.. Steps.Where(s => s!["SaveDraft"] is not null).Select(s => s!["SaveDraft"]!["checklist"]!.GetValue<string>())];

    [Theory]
    [MemberData(nameof(Drafts))]
    public void EveryTextIsCorrectAndInTodaysFormat(string checklist)
    {
        var result = ChecklistParser.Parse(Draft(checklist));

        Assert.Empty(result.Diagnostics);
        Assert.Null(result.Converted);
    }

    [Fact]
    public void EveryAnswerNamesAQuestionAndFits()
    {
        var runs = Steps.Where(s => s!["StartRun"] is not null)
            .ToDictionary(s => s!["as"]!.GetValue<string>(), s => s!["StartRun"]!["checklist"]!.GetValue<string>());
        foreach (var answer in Steps.Select(s => s!["AnswerItem"]).OfType<JsonNode>())
        {
            var definition = ChecklistParser.Parse(Draft(runs[answer["run"]!.GetValue<string>()])).Definition!;
            var key = answer["item"]!.GetValue<string>();
            var item = ChecklistAnswers.Resolve(definition, key);
            Assert.True(item is not null, $"The seed answers \"{key}\", which its checklist doesn't ask.");
            var value = answer["value"]!.GetValue<string>();
            Assert.True(ChecklistAnswers.Fits(item, value), $"\"{value}\" doesn't fit \"{key}\".");
            Assert.True(!ChecklistAnswers.Deviates(item, value) || answer["note"] is not null, $"\"{key}\" deviates without a note.");
        }
    }

    [Fact]
    public void EveryCompletedRunIsComplete()
    {
        foreach (var run in Steps.Select(s => s!["CompleteRun"]?["run"]?.GetValue<string>()).OfType<string>())
        {
            var checklist = Steps.First(s => s!["as"]?.GetValue<string>() == run)!["StartRun"]!["checklist"]!.GetValue<string>();
            var answers = Steps.Select(s => s!["AnswerItem"]).OfType<JsonNode>().Where(a => a["run"]!.GetValue<string>() == run)
                .Select(a => (Item: a["item"]!.GetValue<string>(), Value: a["value"]!.GetValue<string>(), Noted: a["note"] is not null))
                // a changed answer (with its reason) replaces the earlier one, as on the server
                .GroupBy(a => a.Item).Select(g => g.Last());
            Assert.True(ChecklistAnswers.IsComplete(ChecklistParser.Parse(Draft(checklist)).Definition!, answers), $"{run} is not complete.");
        }
    }

    // the checklist's last text in the seed
    private static string Draft(string checklist) =>
        Steps.Last(s => s!["SaveDraft"]?["checklist"]?.GetValue<string>() == checklist)!["SaveDraft"]!["draft"]!.GetValue<string>();

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository's root (AGENTS.md) was not found.");
    }
}
