using Workbook.Language;

namespace Workbook.Tests;

/// <summary>What answers mean: which fit, which deviate, which items show, and when a run is complete.</summary>
public sealed class ChecklistAnswersTests
{
    private static readonly ChecklistDefinition Definition = ChecklistParser.Parse("""
        - Plate {text}
        - Temperature {number °C 2..8}
        - Seal intact {yes/no, expect yes}
          - when no:
            - Seal number {text}
        - Pallets {count}
        - Condition {one of: ok / damaged, expect ok}
          - when deviation:
            - Damage {many of: wrapping / goods}
        - Covered
        - Best before {date, optional}
        """).Definition!;

    private static Item Item(string key) => Definition.Find(key)!;

    [Theory]
    [InlineData("temperature", "4.5", true)]
    [InlineData("temperature", "4,5", false)]
    [InlineData("temperature", "warm", false)]
    [InlineData("pallets", "12", true)]
    [InlineData("pallets", "-1", false)]
    [InlineData("pallets", "1.5", false)]
    [InlineData("seal-intact", "yes", true)]
    [InlineData("seal-intact", "Yes", false)]
    [InlineData("condition", "damaged", true)]
    [InlineData("condition", "broken", false)]
    [InlineData("damage", "wrapping\ngoods", true)]
    [InlineData("damage", "wrapping\nwrapping", false)]
    [InlineData("damage", "pallet", false)]
    [InlineData("covered", "done", true)]
    [InlineData("covered", "yes", false)]
    [InlineData("best-before", "2027-03-01", true)]
    [InlineData("best-before", "01.03.2027", false)]
    [InlineData("plate", "  ", false)]
    public void Fits(string key, string value, bool fits) => Assert.Equal(fits, ChecklistAnswers.Fits(Item(key), value));

    [Theory]
    [InlineData("temperature", "2", false)]
    [InlineData("temperature", "8", false)]
    [InlineData("temperature", "8.1", true)]
    [InlineData("temperature", "1.9", true)]
    [InlineData("seal-intact", "no", true)]
    [InlineData("seal-intact", "yes", false)]
    [InlineData("condition", "damaged", true)]
    [InlineData("pallets", "999", false)]
    [InlineData("temperature", "warm", false)]
    public void Deviates(string key, string value, bool deviates) => Assert.Equal(deviates, ChecklistAnswers.Deviates(Item(key), value));

    [Fact]
    public void ConditionsShowItemsForTheirAnswers()
    {
        var showing = ChecklistAnswers.Showing(Definition, new Dictionary<string, string> { ["seal-intact"] = "no", ["condition"] = "ok" })
            .Select(i => i.Key).ToList();

        Assert.Contains("seal-number", showing);
        Assert.DoesNotContain("damage", showing);
    }

    private static readonly (string, string, bool)[] AllAnswered =
    [
        ("plate", "HH-AB 123", false), ("temperature", "5", false), ("seal-intact", "yes", false), ("pallets", "12", false),
        ("condition", "ok", false), ("covered", "done", false),
    ];

    [Fact]
    public void CompleteWhenEveryRequiredItemThatShowsIsAnswered() =>
        Assert.True(ChecklistAnswers.IsComplete(Definition, AllAnswered));

    [Fact]
    public void IncompleteWhileARequiredItemIsOpen() =>
        Assert.False(ChecklistAnswers.IsComplete(Definition, AllAnswered.Where(a => a.Item1 != "covered")));

    [Fact]
    public void AnItemAConditionShowsIsRequiredToo()
    {
        var sealBroken = AllAnswered.Select(a => a.Item1 == "seal-intact" ? ("seal-intact", "no", true) : a).ToList();

        Assert.False(ChecklistAnswers.IsComplete(Definition, sealBroken));
        Assert.True(ChecklistAnswers.IsComplete(Definition, [.. sealBroken, ("seal-number", "4711", false)]));
    }

    [Fact]
    public void ADeviationNeedsANote()
    {
        var warm = AllAnswered.Select(a => a.Item1 == "temperature" ? ("temperature", "12", false) : a).ToList();

        Assert.False(ChecklistAnswers.IsComplete(Definition, warm));
        Assert.True(ChecklistAnswers.IsComplete(Definition, warm.Select(a => a.Item1 == "temperature" ? (a.Item1, a.Item2, true) : a)));
    }
}
