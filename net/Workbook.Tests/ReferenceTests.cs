using Workbook.Language;

namespace Workbook.Tests;

/// <summary>What the start form's reference looks like: <c>Reference is like "LS-99999"</c> (W-25).</summary>
public sealed class ReferenceTests
{
    [Theory]
    [InlineData("Reference is like \"LS-99999\"")]
    [InlineData("Reference is like \"LS-99999\" / \"MU-99999\", capitals")]
    [InlineData("Reference is pattern \"LS-[0-9]{4}-[0-9]{5}\" (LS-, the year and five digits)")]
    [InlineData("Reference is text 6..12, digits")]
    [InlineData("Reference is scan Code 128, check GS1")]
    public void TheReferenceIsReadAndPrintedBack(string line)
    {
        var source = line + "\n\nPlate: text\n";
        var result = ChecklistParser.Parse(source);

        Assert.Empty(result.Diagnostics);
        Assert.Equal("reference", result.Definition!.Reference!.Key);
        Assert.Null(result.Definition.Find("reference"));
        Assert.Equal(source, ChecklistPrinter.Print(result.Definition));
    }

    [Theory]
    [InlineData("LS-12345", true)]
    [InlineData("ls-12345", true)]
    [InlineData("LS-1234", false)]
    [InlineData("4711", false)]
    public void AReferenceFitsWhatTheChecklistSays(string reference, bool fits)
    {
        var definition = ChecklistParser.Parse("Reference is like \"LS-99999\"\nPlate: text").Definition!;

        Assert.Equal(fits, ChecklistAnswers.Fits(definition.Reference!, reference));
    }

    [Fact]
    public void AQuestionCalledReferenceStaysAQuestion()
    {
        var definition = ChecklistParser.Parse("Reference: text\nPlate: text").Definition!;

        Assert.Null(definition.Reference);
        Assert.NotNull(definition.Find("reference"));
    }

    [Theory]
    [InlineData("Reference is like \"A\"\nReference is like \"B\"\nPlate: text", 2, "described once already, on line 1")]
    [InlineData("# Arrival\nPlate: text\n  Reference is like \"A\"", 3, "not indented")]
    [InlineData("Reference is expect like \"LS-99999\"\nPlate: text", 1, "nothing is only expected")]
    [InlineData("Reference is like \"A\", optional\nPlate: text", 1, "nothing is only expected")]
    [InlineData("Reference is yes / no\nPlate: text", 1, "is not understood here")]
    [InlineData("Reference is like A\nPlate: text", 1, "Masks are in double quotes")]
    public void AMistakeInTheReferenceSaysWhatToWrite(string source, int line, string message)
    {
        var diagnostic = Assert.Single(ChecklistParser.Parse(source).Diagnostics);
        Assert.Equal(line, diagnostic.Line);
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
    }
}
