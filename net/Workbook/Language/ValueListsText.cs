using System.Globalization;

namespace Workbook.Language;

/// <summary>One value list: its name and values, in their order.</summary>
/// <param name="Name">The name (<c>Carriers</c>).</param>
/// <param name="Values">The values.</param>
public sealed record NamedList(string Name, IReadOnlyList<string> Values);

/// <summary>What reading the lists' text gives: the lists, or the first mistake with its line.</summary>
/// <param name="Lists">The lists, when there is no mistake.</param>
/// <param name="Mistake">The first mistake, with its line: <c>Line 3: …</c>.</param>
public sealed record ValueListsResult(IReadOnlyList<NamedList> Lists, string? Mistake);

/// <summary>
/// The warehouse's value lists, written as text (decision W-27): <c># Carriers</c> starts a list, every line after it is one value,
/// empty lines and lines starting with <c>//</c> are skipped. A question takes its answers from a list
/// (<c>Carrier: text from Carriers</c>); a run copies the values when it starts.
/// </summary>
public static class ValueListsText
{
    /// <summary>Reads the lists' text.</summary>
    /// <param name="source">The text.</param>
    /// <returns>The lists, or the first mistake.</returns>
    public static ValueListsResult Read(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var lists = new List<(string Name, List<string> Values, int Line)>();
        var number = 0;
        foreach (var raw in source.Split('\n'))
        {
            number++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
                continue;
            if (line.StartsWith('#'))
            {
                var name = line.TrimStart('#').Trim();
                if (name.Length == 0)
                    return Mistake(number, "say the list's name: # Carriers.");
                if (lists.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    return Mistake(number, $"the list {name} is there already; a name is used once.");
                if (lists.Count > 0 && lists[^1].Values.Count == 0)
                    return Mistake(lists[^1].Line, $"the list {lists[^1].Name} has no values.");
                lists.Add((name, [], number));
                continue;
            }
            if (lists.Count == 0)
                return Mistake(number, "a value comes after a list's name: # Carriers, then one carrier per line.");
            if (!lists[^1].Values.Contains(line, StringComparer.OrdinalIgnoreCase))
                lists[^1].Values.Add(line);
        }
        if (lists.Count > 0 && lists[^1].Values.Count == 0)
            return Mistake(lists[^1].Line, $"the list {lists[^1].Name} has no values.");
        return new([.. lists.Select(l => new NamedList(l.Name, l.Values))], null);
    }

    private static ValueListsResult Mistake(int line, string text) =>
        new([], string.Create(CultureInfo.InvariantCulture, $"Line {line}: {text}"));

    /// <summary>The list of that name (case is ignored), or <see langword="null"/>.</summary>
    /// <param name="lists">The lists.</param>
    /// <param name="name">The name.</param>
    /// <returns>The list.</returns>
    public static NamedList? Find(IReadOnlyList<NamedList> lists, string name)
    {
        ArgumentNullException.ThrowIfNull(lists);
        return lists.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The names of the lists a checklist takes answers from, each once, in the checklist's order.</summary>
    /// <param name="definition">The checklist.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Named(ChecklistDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return [.. new[] { definition.Reference }.Concat(definition.AllItems()).OfType<Item>().Select(i => i.List?.Name).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The names of the lists a checklist takes answers from that the lists don't have.</summary>
    /// <param name="definition">The checklist.</param>
    /// <param name="source">The lists' text.</param>
    /// <returns>The missing names; none when all are there.</returns>
    public static IReadOnlyList<string> Missing(ChecklistDefinition definition, string source)
    {
        var lists = Read(source).Lists;
        return [.. Named(definition).Where(n => Find(lists, n) is null)];
    }

    /// <summary>The definition with the values of the lists it names copied into its questions, as a run keeps it.</summary>
    /// <param name="definition">The checklist.</param>
    /// <param name="source">The lists' text.</param>
    /// <returns>The definition; a question whose list is missing keeps no values.</returns>
    public static ChecklistDefinition WithValues(ChecklistDefinition definition, string source)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var lists = Read(source).Lists;
        Item Fill(Item item) => item with
        {
            List = item.List is { } list && Find(lists, list.Name) is { } found ? list with { Values = found.Values } : item.List,
            Children = [.. item.Children.Select(Fill)],
        };
        return definition with
        {
            Sections = [.. definition.Sections.Select(s => s with { Items = [.. s.Items.Select(Fill)] })],
            Reference = definition.Reference is { } reference ? Fill(reference) : null,
        };
    }
}
