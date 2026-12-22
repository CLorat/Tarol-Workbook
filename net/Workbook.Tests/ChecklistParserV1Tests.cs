using Workbook.Language;

namespace Workbook.Tests;

/// <summary>
/// The first format (<c>- Item {kind}</c>): drafts written in it are still read, every mistake still named, and the text comes
/// back converted to today's format, which reads to the same checklist.
/// </summary>
public sealed class ChecklistParserV1Tests
{
    private const string Inbound = """
        # Arrival
        Check the truck before it is unloaded.

        - Truck licence plate {text}
        - Load space temperature {number °C 2..8}
          > Out of range: call the shift lead before unloading.
        - Seal intact {yes/no, expect yes}
          - when no:
            - Seal number {text}
            - Photo taken by the shift lead
        - [ ] Delivery note checked

        # Unloading
        - Pallets as per delivery note {count}
        - Pallet condition {one of: ok / damaged / rejected, expect ok}
          - when damaged / rejected:
            - What is damaged {many of: wrapping / goods / pallet}
        - Best before {date, optional, #bbd}
        """;

    [Fact]
    public void ReadsSectionsItemsAndConditions()
    {
        var result = ChecklistParser.Parse(Inbound);

        Assert.Empty(result.Diagnostics);
        var definition = Assert.IsType<ChecklistDefinition>(result.Definition);
        Assert.Equal(["Arrival", "Unloading"], definition.Sections.Select(s => s.Title));
        Assert.Equal("Check the truck before it is unloaded.", definition.Sections[0].Text);
        Assert.Equal(10, result.ItemCount);

        var temperature = definition.Find("load-space-temperature")!;
        Assert.Equal(ItemKind.Number, temperature.Kind);
        Assert.Equal("°C", temperature.Unit);
        Assert.Equal(2m, temperature.Min);
        Assert.Equal(8m, temperature.Max);
        Assert.Equal("Out of range: call the shift lead before unloading.", temperature.Hint);
        Assert.Equal(5, temperature.Line);

        var seal = definition.Find("seal-intact")!;
        Assert.Equal(ItemKind.YesNo, seal.Kind);
        Assert.Equal(["yes"], seal.Expect);
        Assert.Equal(["seal-number", "photo-taken-by-the-shift-lead"], seal.Children.Select(c => c.Key));
        Assert.Equal(["no"], seal.Children[0].When!.Values);
        Assert.Equal(ItemKind.Check, seal.Children[1].Kind);

        Assert.Equal(ItemKind.Check, definition.Find("delivery-note-checked")!.Kind);
        var condition = definition.Find("pallet-condition")!;
        Assert.Equal(["ok", "damaged", "rejected"], condition.Options);
        Assert.Equal(["damaged", "rejected"], condition.Children[0].When!.Values);
        Assert.Equal(ItemKind.ManyOf, condition.Children[0].Kind);

        var bestBefore = definition.Find("bbd")!;
        Assert.True(bestBefore.Optional);
        Assert.Equal(ItemKind.Date, bestBefore.Kind);
    }

    [Fact]
    public void TheDefinitionSurvivesItsJson()
    {
        var definition = ChecklistParser.Parse(Inbound).Definition!;
        var json = definition.ToJson();

        var again = ChecklistDefinition.FromJson(json);

        Assert.Equal(json, again.ToJson());
        Assert.Contains("\"kind\":\"YesNo\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ConvertsToTodaysFormatWhichReadsToTheSameChecklist()
    {
        var old = ChecklistParser.Parse(Inbound);

        var converted = Assert.IsType<string>(old.Converted);
        var again = ChecklistParser.Parse(converted);

        Assert.Empty(again.Diagnostics);
        Assert.Null(again.Converted);
        Assert.Equal(WithoutLines(old.Definition!), WithoutLines(again.Definition!));
        Assert.Equal(old.ItemCount, again.ItemCount);
        Assert.Equal("""
            # Arrival
            > Check the truck before it is unloaded.
            Truck licence plate: text
            Load space temperature: number °C 2..8
              > Out of range: call the shift lead before unloading.
            Seal intact: yes / no, expect yes
              If no:
                Seal number: text
                Photo taken by the shift lead
            Delivery note checked

            # Unloading
            Pallets as per delivery note: count
            Pallet condition: ok / damaged / rejected, expect ok
              If damaged or rejected:
                What is damaged: many of wrapping / goods / pallet
            Best before: date, optional, #bbd

            """, converted);
    }

    [Theory]
    [InlineData("- Covered: yes {check}")]
    [InlineData("- Plate {text, #plate-2}\n- Temperature {number °C -25.5.., optional}")]
    [InlineData("- Pallets {count ..40}\n  - when deviation:\n    - Why {text}\n  > More than 40: call the office.")]
    public void ConvertsTheCornersToo(string source)
    {
        var old = ChecklistParser.Parse(source);
        Assert.Empty(old.Diagnostics);

        var again = ChecklistParser.Parse(old.Converted!);

        Assert.Empty(again.Diagnostics);
        Assert.Equal(WithoutLines(old.Definition!), WithoutLines(again.Definition!));
    }

    [Fact]
    public void ATextWithAMistakeIsNotConverted() => Assert.Null(ChecklistParser.Parse("- Plate {txt}").Converted);

    internal static string WithoutLines(ChecklistDefinition definition) =>
        System.Text.RegularExpressions.Regex.Replace(definition.ToJson(), "\"line\":\\d+,?", "");

    [Theory]
    [InlineData("- Plate {text}\n- Plate {text}", 2, "Two items have the key \"plate\"")]
    [InlineData("# Arrival\n- Temperature {number 8..2}", 2, "The range starts above its end")]
    [InlineData("- Temperature {numbr}", 1, "\"numbr\" is no kind of answer")]
    [InlineData("- Condition {one of: ok}", 1, "at least two options")]
    [InlineData("- Seal intact {yes/no}\n  - when maybe:\n    - Seal number {text}", 2, "answered yes or no")]
    [InlineData("- Seal intact {yes/no}\n  - when deviation:\n    - Seal number {text}", 2, "no expected answer")]
    [InlineData("- Seal intact {yes/no}\n  - Seal number {text}", 2, "needs a condition")]
    [InlineData("- Seal intact {yes/no}\n  - when no:", 2, "at least one item indented below it")]
    [InlineData("- when no:\n  - Seal number {text}", 1, "indented below the item")]
    [InlineData("# Arrival\n- Plate {text}\n# Unloading", 3, "has no item")]
    [InlineData("- Plate {text, #Plate}", 1, "A key is lowercase")]
    [InlineData("- Plate {text, yes/no}", 1, "asks for one thing")]
    [InlineData("- Pallets {count pallets}", 1, "A count has no unit")]
    [InlineData("- Pallets {count 1..x}", 1, "\"1..x\" is no range")]
    [InlineData("- Temperature {number °C 2..7..9}", 1, "\"2..7..9\" is no range")]
    [InlineData("- Pallets {count 0.5..2}", 1, "whole numbers")]
    [InlineData("- Plate {text, expect yes}", 1, "Only a yes/no or a one-of item expects")]
    [InlineData("- Condition {one of: ok / bad, expect fine}", 1, "\"fine\" is no option")]
    [InlineData("- {text}", 1, "needs a text")]
    [InlineData("- Temperature {number} °C", 1, "goes at its end")]
    [InlineData("\t- Plate", 1, "spaces, not tabs")]
    public void NamesMistakesAtTheirLines(string source, int line, string message)
    {
        var result = ChecklistParser.Parse(source);

        Assert.Null(result.Definition);
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Message.Contains(message, StringComparison.Ordinal));
        Assert.Equal(line, diagnostic.Line);
    }

    [Fact]
    public void ACorrectTextHasNoMistakeEvenWithCommentsAndOpenRanges()
    {
        var result = ChecklistParser.Parse("""
            <!-- written by the inbound team -->
            - Pallets {count 1..}
            - Weight {number kg ..1200}
            - Temperature {number °C -25.5..-18}
            """);

        Assert.Empty(result.Diagnostics);
        var definition = result.Definition!;
        Assert.Equal(1m, definition.Find("pallets")!.Min);
        Assert.Null(definition.Find("pallets")!.Max);
        Assert.Equal(1200m, definition.Find("weight")!.Max);
        Assert.Equal(-25.5m, definition.Find("temperature")!.Min);
        Assert.Equal("", definition.Sections[0].Title);
    }
}
