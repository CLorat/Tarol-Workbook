using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Workbook.Language;

/// <summary>A mistake in a checklist's text, at its line (from 1).</summary>
/// <param name="Line">The line.</param>
/// <param name="Message">What is wrong, and how to write it.</param>
public sealed record Diagnostic(int Line, string Message);

/// <summary>What the parser read: the definition when the text has no mistake, and the mistakes.</summary>
/// <param name="Definition">The definition, or <see langword="null"/> when there is a mistake.</param>
/// <param name="Diagnostics">The mistakes, by line.</param>
/// <param name="ItemCount">How many items the text has (with the ones conditions show).</param>
public sealed record ParseResult(ChecklistDefinition? Definition, IReadOnlyList<Diagnostic> Diagnostics, int ItemCount);

/// <summary>
/// Reads the checklist language (docs/checklist-language.md): <c># headings</c> start sections, <c>- items</c> are what a worker
/// answers, <c>{…}</c> at an item's end says what it asks for, <c>&gt; lines</c> are hints, and <c>- when …:</c> under an item
/// shows the items indented below it only for those answers. Deterministic and without reflection.
/// </summary>
public static partial class ChecklistParser
{
    /// <summary>The longest key an item may have.</summary>
    public const int MaxKeyLength = 60;

    /// <summary>The longest label an item may have.</summary>
    public const int MaxLabelLength = 300;

    /// <summary>Reads a checklist's text.</summary>
    /// <param name="source">The text.</param>
    /// <returns>The definition and the mistakes.</returns>
    public static ParseResult Parse(string source)
    {
        var reader = new Reader(source);
        return reader.Read();
    }

    /// <summary>The key a label gives: lowercase letters and digits joined by hyphens, umlauts written out (ä → ae).</summary>
    /// <param name="label">The label.</param>
    /// <returns>The key; empty when the label has no letter or digit.</returns>
    public static string KeyOf(string label)
    {
        var text = new StringBuilder();
        foreach (var c in label.ToLowerInvariant())
        {
            switch (c)
            {
                case 'ä': text.Append("ae"); break;
                case 'ö': text.Append("oe"); break;
                case 'ü': text.Append("ue"); break;
                case 'ß': text.Append("ss"); break;
                default:
                    if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
                        text.Append(c);
                    else if (char.IsLetter(c))
                        text.Append(Fold(c));
                    else
                        text.Append('-');
                    break;
            }
        }
        var key = Hyphens().Replace(text.ToString(), "-").Trim('-');
        return key.Length <= MaxKeyLength ? key : key[..MaxKeyLength].TrimEnd('-');
    }

    // é → e and the like: the letter without its accent (a table: the host runs with invariant globalization, which has no
    // Unicode normalization), or a hyphen for a letter it doesn't know
    private static string Fold(char c)
    {
        foreach (var (letters, basic) in Accents)
        {
            if (letters.Contains(c, StringComparison.Ordinal))
                return basic;
        }
        return "-";
    }

    private static readonly (string Letters, string Basic)[] Accents =
    [
        ("àáâãåāăą", "a"), ("æ", "ae"), ("çćčĉ", "c"), ("ďđ", "d"), ("èéêëēėęě", "e"), ("ğ", "g"), ("ìíîïīį", "i"), ("ł", "l"),
        ("ñńňņ", "n"), ("òóôõøōő", "o"), ("œ", "oe"), ("řŕ", "r"), ("śšşș", "s"), ("ťţț", "t"), ("ùúûūůűų", "u"), ("ýÿ", "y"),
        ("źžż", "z"),
    ];

    [GeneratedRegex("-+")]
    private static partial Regex Hyphens();

    [GeneratedRegex(@"^(-?\d+(?:\.\d+)?)?\.\.(-?\d+(?:\.\d+)?)?$")]
    internal static partial Regex Range();

    [GeneratedRegex(@"^#[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex KeyPart();

    private sealed class Reader(string source)
    {
        private readonly List<Diagnostic> diagnostics = [];
        private readonly HashSet<string> keys = new(StringComparer.Ordinal);
        private readonly List<SectionBuilder> sections = [];
        private int count;

        public ParseResult Read()
        {
            var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            // the open items and conditions by indentation: the last entry is where an indented line belongs
            var stack = new List<Open>();
            SectionBuilder? section = null;
            for (var i = 0; i < lines.Length; i++)
            {
                var number = i + 1;
                var raw = lines[i];
                if (raw.Trim().Length == 0)
                    continue;
                if (raw.TrimStart(' ').StartsWith('\t'))
                {
                    Error(number, "Indent with spaces, not tabs.");
                    continue;
                }
                var indent = raw.Length - raw.TrimStart(' ').Length;
                var line = raw.Trim();

                if (line.StartsWith("<!--", StringComparison.Ordinal) || line.StartsWith("//", StringComparison.Ordinal))
                    continue;

                if (line.StartsWith('#'))
                {
                    if (indent > 0)
                    {
                        Error(number, "A heading starts at the beginning of the line.");
                        continue;
                    }
                    var title = line.TrimStart('#').Trim();
                    if (title.Length == 0)
                    {
                        Error(number, "A heading needs a title: # Arrival.");
                        continue;
                    }
                    section = new SectionBuilder(title) { Line = number };
                    sections.Add(section);
                    stack.Clear();
                    continue;
                }

                if (line.StartsWith('>'))
                {
                    var hint = line[1..].Trim();
                    // a hint belongs to the item it is indented under, or to the last item
                    var target = stack.LastOrDefault(o => o.Item is not null && o.Indent < indent)?.Item
                        ?? stack.LastOrDefault(o => o.Item is not null)?.Item;
                    if (target is null)
                    {
                        Error(number, "A hint (> …) goes below an item.");
                        continue;
                    }
                    target.Hint = target.Hint is null ? hint : target.Hint + "\n" + hint;
                    continue;
                }

                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || line is "-" or "*")
                {
                    var content = line.Length > 1 ? line[2..].Trim() : "";
                    while (stack.Count > 0 && stack[^1].Indent >= indent)
                        stack.RemoveAt(stack.Count - 1);
                    var parent = stack.Count > 0 ? stack[^1] : null;

                    if (WhenLine(content) is { } when)
                    {
                        if (parent?.Item is not { } owner)
                        {
                            Error(number, "A condition (- when …:) is indented below the item whose answer it asks.");
                            continue;
                        }
                        var condition = Condition(owner, when, number);
                        stack.Add(new Open(indent, null, condition is null ? null : new ConditionBuilder(owner, condition)));
                        continue;
                    }

                    if (parent is { Item: not null })
                    {
                        Error(number, "An item below an item needs a condition: - when no: on the line between them.");
                        continue;
                    }
                    var item = Item(content, number);
                    if (item is null)
                        continue;
                    if (parent?.Condition is { } under)
                    {
                        item.When = under.Condition;
                        under.Owner.Children.Add(item);
                    }
                    else if (parent is not null)
                    {
                        // below a condition that had a mistake: read the item, but it belongs nowhere
                    }
                    else
                    {
                        section ??= AddUntitled();
                        section.Items.Add(item);
                    }
                    stack.Add(new Open(indent, item, null));
                    continue;
                }

                // plain text: the section's text before its first item
                if (section is null || section.Items.Count > 0 || stack.Count > 0)
                {
                    Error(number, section is null
                        ? "Start with a heading (# Arrival) or an item (- Delivery note number {text})."
                        : "Text goes right below a heading; an item starts with - and a hint with >.");
                    continue;
                }
                section.Text = section.Text is null ? line : section.Text + "\n" + line;
            }

            if (count == 0 && diagnostics.Count == 0)
                Error(1, "A checklist needs at least one item: - Delivery note number {text}.");
            foreach (var empty in sections.Where(s => s.Items.Count == 0 && s.Text is null && s.Title.Length > 0))
                Error(empty.Line, $"The section \"{empty.Title}\" has no item.");
            foreach (var builder in conditionsWithoutItems)
                Error(builder.Line, "A condition needs at least one item indented below it.");

            var ordered = diagnostics.OrderBy(d => d.Line).ToList();
            var definition = ordered.Count == 0
                ? new ChecklistDefinition(sections.Select(s => new Section(s.Title, s.Text, s.Items.Select(b => b.Build()).ToList())).ToList())
                : null;
            return new ParseResult(definition, ordered, count);
        }

        private readonly List<(int Line, ItemBuilder Owner, Condition Condition)> conditions = [];

        private IEnumerable<ConditionLine> conditionsWithoutItems =>
            conditions.Where(c => !c.Owner.Children.Any(child => ReferenceEquals(child.When, c.Condition)))
                .Select(c => new ConditionLine(c.Line));

        private SectionBuilder AddUntitled()
        {
            var untitled = new SectionBuilder("");
            sections.Add(untitled);
            return untitled;
        }

        private void Error(int line, string message) => diagnostics.Add(new Diagnostic(line, message));

        // "when no:" → "no"; null when the line is no condition
        private static string? WhenLine(string content)
        {
            if (!content.StartsWith("when ", StringComparison.OrdinalIgnoreCase) || !content.EndsWith(':'))
                return null;
            return content[5..^1].Trim();
        }

        private Condition? Condition(ItemBuilder owner, string text, int line)
        {
            var values = text.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (values.Length == 0)
            {
                Error(line, "Say which answers show the items below: - when no:.");
                return null;
            }
            var deviation = false;
            var shown = new List<string>();
            foreach (var value in values)
            {
                if (value.Equals("deviation", StringComparison.OrdinalIgnoreCase))
                {
                    if (owner.Kind is ItemKind.Check or ItemKind.Text or ItemKind.Date or ItemKind.ManyOf
                        || (owner.Kind is ItemKind.YesNo or ItemKind.OneOf && owner.Expect.Count == 0)
                        || (owner.Kind is ItemKind.Number or ItemKind.Count && owner.Min is null && owner.Max is null))
                    {
                        Error(line, $"\"{owner.Label}\" has no expected answer, so no deviation: give it a range (2..8) or expect.");
                        return null;
                    }
                    deviation = true;
                    continue;
                }
                switch (owner.Kind)
                {
                    case ItemKind.YesNo when value.ToLowerInvariant() is "yes" or "no":
                        shown.Add(value.ToLowerInvariant());
                        break;
                    case ItemKind.OneOf when owner.Options.Contains(value, StringComparer.Ordinal):
                        shown.Add(value);
                        break;
                    case ItemKind.YesNo:
                        Error(line, $"\"{owner.Label}\" is answered yes or no: - when yes: or - when no:.");
                        return null;
                    case ItemKind.OneOf:
                        Error(line, $"\"{value}\" is no option of \"{owner.Label}\" ({string.Join(" / ", owner.Options)}).");
                        return null;
                    default:
                        Error(line, $"A condition below \"{owner.Label}\" can only ask for a deviation: - when deviation:.");
                        return null;
                }
            }
            var condition = new Condition(shown, deviation);
            conditions.Add((line, owner, condition));
            return condition;
        }

        private ItemBuilder? Item(string content, int line)
        {
            if (content.StartsWith("[ ] ", StringComparison.Ordinal) || content.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase))
                content = content[4..].Trim();
            else if (content is "[ ]" or "[x]" or "[X]")
                content = "";

            string label = content;
            string? spec = null;
            var open = content.LastIndexOf('{');
            if (content.EndsWith('}'))
            {
                if (open < 0)
                {
                    Error(line, "A } without its {: write what the item asks for as {number 2..8}.");
                    return null;
                }
                label = content[..open].Trim();
                spec = content[(open + 1)..^1];
            }
            else if (open >= 0)
            {
                Error(line, "What an item asks for goes at its end, in { }: - Temperature {number °C 2..8}.");
                return null;
            }
            if (label.Length == 0)
            {
                Error(line, "An item needs a text the worker reads: - Seal intact {yes/no}.");
                return null;
            }
            if (label.Length > MaxLabelLength)
            {
                Error(line, $"An item's text has at most {MaxLabelLength} characters; put more into a hint (> …).");
                return null;
            }
            var item = new ItemBuilder(label, line);
            if (spec is not null && !Spec(item, spec, line))
                return null;
            item.Key ??= KeyOf(label);
            if (item.Key.Length == 0)
            {
                Error(line, "This item's text gives no key (it has no letter or digit): give one with {…, #key}.");
                return null;
            }
            if (!keys.Add(item.Key))
            {
                Error(line, $"Two items have the key \"{item.Key}\": change a text, or give one its own key with {{…, #other-key}}.");
                return null;
            }
            count++;
            return item;
        }

        // {number °C 2..8, optional, #temp}: returns false after an error
        private bool Spec(ItemBuilder item, string spec, int line)
        {
            var parts = spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var typed = false;
            List<string>? expect = null;
            foreach (var part in parts)
            {
                var lower = part.ToLowerInvariant();
                if (lower == "optional")
                {
                    item.Optional = true;
                    continue;
                }
                if (lower == "required")
                    continue;
                if (part.StartsWith('#'))
                {
                    if (!KeyPart().IsMatch(part) || part.Length - 1 > MaxKeyLength)
                    {
                        Error(line, $"A key is lowercase letters and digits joined by hyphens, at most {MaxKeyLength}: #seal-number.");
                        return false;
                    }
                    item.Key = part[1..];
                    continue;
                }
                if (lower.StartsWith("expect ", StringComparison.Ordinal))
                {
                    expect = [.. part[7..].Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
                    if (expect.Count == 0)
                    {
                        Error(line, "Say which answer is expected: expect yes.");
                        return false;
                    }
                    continue;
                }
                if (typed)
                {
                    Error(line, $"\"{part}\" is not understood here; an item asks for one thing: {{yes/no, expect yes, optional}}.");
                    return false;
                }
                typed = true;
                if (!Kind(item, part, line))
                    return false;
            }

            if (expect is not null)
            {
                switch (item.Kind)
                {
                    case ItemKind.YesNo:
                        var lowered = expect.Select(e => e.ToLowerInvariant()).ToList();
                        if (lowered.Any(e => e is not ("yes" or "no")))
                        {
                            Error(line, "A yes/no item expects yes or no: {yes/no, expect yes}.");
                            return false;
                        }
                        item.Expect.AddRange(lowered.Distinct());
                        break;
                    case ItemKind.OneOf:
                        var unknown = expect.FirstOrDefault(e => !item.Options.Contains(e, StringComparer.Ordinal));
                        if (unknown is not null)
                        {
                            Error(line, $"\"{unknown}\" is no option of this item ({string.Join(" / ", item.Options)}).");
                            return false;
                        }
                        item.Expect.AddRange(expect.Distinct());
                        break;
                    default:
                        Error(line, "Only a yes/no or a one-of item expects an answer; a number or a count takes a range: {number 2..8}.");
                        return false;
                }
            }
            return true;
        }

        private bool Kind(ItemBuilder item, string part, int line)
        {
            var lower = part.ToLowerInvariant();
            if (lower.StartsWith("one of:", StringComparison.Ordinal) || lower.StartsWith("many of:", StringComparison.Ordinal))
            {
                item.Kind = lower.StartsWith('o') ? ItemKind.OneOf : ItemKind.ManyOf;
                var options = part[(part.IndexOf(':', StringComparison.Ordinal) + 1)..]
                    .Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (options.Length < 2)
                {
                    Error(line, "A choice has at least two options, separated by /: {one of: ok / damaged / rejected}.");
                    return false;
                }
                var twice = options.GroupBy(o => o, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
                if (twice is not null)
                {
                    Error(line, $"The option \"{twice.Key}\" is there twice.");
                    return false;
                }
                item.Options.AddRange(options);
                return true;
            }

            var words = part.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            switch (words[0].ToLowerInvariant())
            {
                case "check" when words.Length == 1:
                    item.Kind = ItemKind.Check;
                    return true;
                case "yes/no" when words.Length == 1:
                    item.Kind = ItemKind.YesNo;
                    return true;
                case "text" when words.Length == 1:
                    item.Kind = ItemKind.Text;
                    return true;
                case "date" when words.Length == 1:
                    item.Kind = ItemKind.Date;
                    return true;
                case "number":
                case "count":
                    item.Kind = words[0].Equals("count", StringComparison.OrdinalIgnoreCase) ? ItemKind.Count : ItemKind.Number;
                    return Measure(item, words.Skip(1).ToList(), line);
                case "check" or "yes/no" or "text" or "date":
                    Error(line, $"{words[0]} takes nothing more; a unit and a range belong to a number: {{number °C 2..8}}.");
                    return false;
                default:
                    Error(line, $"\"{part}\" is no kind of answer. Use check, yes/no, number, count, text, date, one of: a / b or many of: a / b.");
                    return false;
            }
        }

        // number °C 2..8 / count 1.. : a unit (any words that are no range) and at most one range
        private bool Measure(ItemBuilder item, List<string> words, int line)
        {
            var unit = new List<string>();
            var ranged = false;
            foreach (var word in words)
            {
                var range = Range().Match(word);
                if (!range.Success || word == "..")
                {
                    if (word.Contains("..", StringComparison.Ordinal))
                    {
                        Error(line, $"\"{word}\" is no range: write numbers with a decimal point, from..to, from.. or ..to: {{number °C 2..8}}.");
                        return false;
                    }
                    unit.Add(word);
                    continue;
                }
                if (ranged)
                {
                    Error(line, "An item has one range: {number °C 2..8}.");
                    return false;
                }
                ranged = true;
                item.Min = range.Groups[1].Success ? Number(range.Groups[1].Value) : null;
                item.Max = range.Groups[2].Success ? Number(range.Groups[2].Value) : null;
                if (item.Min > item.Max)
                {
                    Error(line, $"The range starts above its end: {word}.");
                    return false;
                }
                if (item.Kind == ItemKind.Count && ((item.Min is { } low && (low < 0 || low % 1 != 0)) || (item.Max is { } high && high % 1 != 0)))
                {
                    Error(line, "A count's range is whole numbers from 0: {count 1..24}.");
                    return false;
                }
            }
            if (item.Kind == ItemKind.Count && unit.Count > 0)
            {
                Error(line, $"A count has no unit (\"{string.Join(' ', unit)}\"); say what is counted in the text: - Pallets {{count}}.");
                return false;
            }
            item.Unit = unit.Count > 0 ? string.Join(' ', unit) : null;
            return true;
        }

        private static decimal Number(string text) =>
            decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    private sealed record Open(int Indent, ItemBuilder? Item, ConditionBuilder? Condition);

    private sealed record ConditionBuilder(ItemBuilder Owner, Condition Condition);

    private sealed record ConditionLine(int Line);

    private sealed class SectionBuilder(string title)
    {
        public string Title { get; } = title;
        public string? Text { get; set; }
        public List<ItemBuilder> Items { get; } = [];
        public int Line { get; init; }
    }

    private sealed class ItemBuilder(string label, int line)
    {
        public string? Key { get; set; }
        public string Label { get; } = label;
        public ItemKind Kind { get; set; } = ItemKind.Check;
        public string? Unit { get; set; }
        public decimal? Min { get; set; }
        public decimal? Max { get; set; }
        public List<string> Options { get; } = [];
        public List<string> Expect { get; } = [];
        public bool Optional { get; set; }
        public string? Hint { get; set; }
        public Condition? When { get; set; }
        public List<ItemBuilder> Children { get; } = [];
        public int Line { get; } = line;

        public Item Build() => new(Key!, Label, Kind, Unit, Min, Max, Options, Expect, Optional, Hint, When,
            Children.Select(c => c.Build()).ToList(), Line);
    }
}
