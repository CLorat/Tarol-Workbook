using System.Text.RegularExpressions;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>The language's description: built in, every example in it correct, and the prompt a chat AI gets.</summary>
public sealed partial class ChecklistLanguageTests
{
    [GeneratedRegex("```checklist\n(?<text>.*?)```", RegexOptions.Singleline)]
    private static partial Regex Example();

    public static TheoryData<int> Examples() => [.. Enumerable.Range(0, Example().Count(ChecklistLanguage.Description))];

    [Theory]
    [MemberData(nameof(Examples))]
    public void EveryExampleInTheDescriptionIsCorrect(int index)
    {
        var text = Example().Matches(ChecklistLanguage.Description)[index].Groups["text"].Value;

        var result = ChecklistParser.Parse(text);

        Assert.Empty(result.Diagnostics);
        Assert.Null(result.Converted);
    }

    [Fact]
    public void TheDescriptionHasExamplesOfEveryConstruct()
    {
        var all = string.Concat(Example().Matches(ChecklistLanguage.Description).Select(m => m.Groups["text"].Value));

        Assert.True(Example().Count(ChecklistLanguage.Description) >= 4);
        foreach (var construct in new[] { "# ", "> ", "If no:", "If deviation:", " is not ", "For each", ", as many as needed", "many of", "expect", "optional", "count", "number", "date", "//" })
            Assert.Contains(construct, all, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePromptHoldsTheWholeDescriptionAndAsksForTheTextOnly()
    {
        Assert.Contains(ChecklistLanguage.Description, ChecklistLanguage.Prompt, StringComparison.Ordinal);
        Assert.Contains("```checklist code block", ChecklistLanguage.Instructions, StringComparison.Ordinal);
        Assert.EndsWith("must be right):\n", ChecklistLanguage.Prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Here it is:\n```checklist\n# A\nPlate: text\n```\nGood luck.", "# A\nPlate: text\n")]
    [InlineData("```\nPlate: text\n", "Plate: text\n")]
    [InlineData("  Plate: text  ", "Plate: text\n")]
    [InlineData("```checklist\r\nPlate: text\r\n```", "Plate: text\n")]
    public void TakesTheTextFromAnAnswer(string answer, string text) => Assert.Equal(text, ChecklistLanguage.Extract(answer));
}
