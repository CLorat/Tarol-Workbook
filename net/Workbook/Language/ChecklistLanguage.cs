using System.Text;

namespace Workbook.Language;

/// <summary>
/// The language's description (docs/checklist-language.md, built into the assembly) and the prompt that has a chat AI write a
/// checklist in it: the editor shows the one and copies the other, and the host's AI drafting sends it.
/// </summary>
public static class ChecklistLanguage
{
    private static readonly Lazy<string> Text = new(() =>
    {
        using var stream = typeof(ChecklistLanguage).Assembly.GetManifestResourceStream("checklist-language.md")
            ?? throw new InvalidOperationException("The language's description (checklist-language.md) is not in the assembly.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    });

    /// <summary>The description, as Markdown.</summary>
    public static string Description => Text.Value;

    /// <summary>
    /// What a chat AI is told before the admin's request: who it writes for, that it answers with the checklist's text only,
    /// and the whole description.
    /// </summary>
    public static string Instructions => $"""
        You write checklists for a warehouse in the Tarol Workbook checklist language, described below. Workers answer the
        checklist on a phone, so keep questions short and concrete, use the kinds of answers the language has, mark what is
        expected (ranges, expect) so that deviations are caught, use If for questions that only matter for some answers and
        For each for things that are counted. Write English unless asked otherwise.
        Answer with the checklist's text only, in one ```checklist code block, without explanations.

        {Description}
        """;

    /// <summary>The text the editor's Copy for a chat AI button copies: the instructions, then where the request goes.</summary>
    public static string Prompt => Instructions + """


        ---

        The checklist I need (describe it here: what is checked, when, by whom, what must be right):

        """;

    /// <summary>
    /// The checklist's text in an AI's answer: the first <c>```</c> code block, or the whole answer when it has none.
    /// </summary>
    /// <param name="answer">The AI's answer.</param>
    /// <returns>The text, ending with a newline.</returns>
    public static string Extract(string answer)
    {
        var lines = answer.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.FindIndex(lines, l => l.TrimStart().StartsWith("```", StringComparison.Ordinal));
        if (start >= 0)
        {
            var end = Array.FindIndex(lines, start + 1, l => l.TrimStart().StartsWith("```", StringComparison.Ordinal));
            var body = lines[(start + 1)..(end < 0 ? lines.Length : end)];
            return string.Join('\n', body).Trim('\n') + "\n";
        }
        return answer.Trim() + "\n";
    }
}
