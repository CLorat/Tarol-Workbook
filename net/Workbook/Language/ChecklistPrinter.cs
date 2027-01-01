using System.Globalization;
using System.Text;

namespace Workbook.Language;

/// <summary>
/// Writes a definition as text, which <see cref="ChecklistParser"/> reads back to the same definition: the parser's tests use it
/// to prove that every construct survives being written out.
/// </summary>
public static class ChecklistPrinter
{
    /// <summary>The text of a definition.</summary>
    /// <param name="definition">The definition.</param>
    /// <returns>The text, ending with a newline.</returns>
    public static string Print(ChecklistDefinition definition)
    {
        var writer = new Writer(definition);
        if (definition.Reference is { } reference)
            writer.StartReference(reference);
        if (definition.Asset is { } asset)
            writer.Asset(asset);
        foreach (var section in definition.Sections)
            writer.Section(section);
        if (definition.Summary is { } summary)
            writer.Summary(summary);
        return writer.ToString();
    }

    private sealed class Writer(ChecklistDefinition definition)
    {
        private readonly StringBuilder text = new();
        private readonly List<Item> all = definition.AllItems().ToList();

        public override string ToString() => text.ToString().TrimEnd('\n') + "\n";

        // Reference is like "LS-99999": a plain text's kind goes without saying
        public void StartReference(Item reference)
        {
            var spec = Spec(reference);
            Line(0, "Reference is " + (spec.StartsWith("text, ", StringComparison.Ordinal) ? spec[6..] : spec));
        }

        public void Asset(AssetUse asset) =>
            Line(0, $"Asset is {asset.Type}" + (asset.Show is { } show ? ", show " + string.Join(" / ", show) : ""));

        public void Summary(IReadOnlyList<SummaryLine> lines)
        {
            text.Append('\n');
            Line(0, "Summary:");
            foreach (var line in lines)
                Line(2, $"{line.Label}: {MeasureText(line)}");
        }

        private string MeasureText(SummaryLine line) => line.Measure switch
        {
            Measure.Deviations => "count of deviations",
            Measure.Count => "count of " + (all.First(i => i.Key == line.Of) is { Kind: ItemKind.Repeat } repeat ? repeat.Label : Name(line.Of!)),
            Measure.Sum => "sum of " + Name(line.Of!),
            Measure.Average => "average of " + Name(line.Of!),
            Measure.Lowest => "lowest of " + Name(line.Of!),
            Measure.Highest => "highest of " + Name(line.Of!),
            _ => line.Measure switch
            {
                Measure.TotalTime => "total ",
                Measure.AverageTime => "average ",
                Measure.ShortestTime => "shortest ",
                Measure.LongestTime => "longest ",
                _ => "",
            } + $"time from {Name(line.Of!)} to {Name(line.To!)}",
        };

        public void Section(Section section)
        {
            if (text.Length > 0)
                text.Append('\n');
            var indent = 0;
            if (section.When is { } when)
            {
                Line(0, $"If {Reference(when)}:");
                indent = 2;
            }
            if (section.Title.Length > 0)
                Line(indent, "# " + section.Title);
            foreach (var line in Lines(section.Text))
                Line(indent, "> " + line);
            Item? previous = null;
            foreach (var item in section.Items)
            {
                Item(item, indent, previous);
                previous = item;
            }
        }

        private void Item(Item item, int indent, Item? previous)
        {
            switch (item.Kind)
            {
                case ItemKind.Group:
                    Line(indent, $"If {Reference(item.When!)}:");
                    Children(item.Children, indent + 2);
                    return;
                case ItemKind.Repeat:
                    var repeat = item.Repeat!;
                    var name = repeat.Source switch
                    {
                        RepeatSource.Rows when previous is { Kind: ItemKind.Count or ItemKind.OneOf or ItemKind.ManyOf } => ", as many as needed",
                        RepeatSource.Count or RepeatSource.Choices when previous?.Key != repeat.Of => " in " + Name(repeat.Of!),
                        _ => "",
                    };
                    Line(indent, $"For each {repeat.Noun}{name}:");
                    Children(item.Children, indent + 2);
                    return;
            }
            var spec = Spec(item);
            Line(indent, spec.Length == 0 ? item.Label : $"{item.Label}: {spec}");
            foreach (var line in Lines(item.Hint))
                Line(indent + 2, "> " + line);
            // the items below a question, one If per run of the same condition
            string? open = null;
            Item? last = null;
            foreach (var child in item.Children)
            {
                var condition = child.When is { } when ? (when.Of is null ? Values(when, item) : Reference(when)) : "";
                if (condition != open)
                {
                    Line(indent + 2, $"If {condition}:");
                    open = condition;
                    last = null;
                }
                Item(child, indent + 4, last);
                last = child;
            }
        }

        private void Children(IReadOnlyList<Item> children, int indent)
        {
            Item? previous = null;
            foreach (var child in children)
            {
                Item(child, indent, previous);
                previous = child;
            }
        }

        // what a question asks: "" for a tick whose text has no colon
        private string Spec(Item item)
        {
            var parts = new List<string>();
            switch (item.Kind)
            {
                case ItemKind.Check:
                    if (item.Label.Contains(':', StringComparison.Ordinal) || item.Optional || item.Key != ChecklistParser.KeyOf(item.Label))
                        parts.Add("check");
                    break;
                case ItemKind.Damages:
                    parts.Add("damages");
                    break;
                case ItemKind.YesNo:
                    parts.Add("yes / no");
                    break;
                case ItemKind.Number or ItemKind.Count:
                    var measure = new List<string> { item.Kind == ItemKind.Count ? "count" : "number" };
                    if (item.Unit is { } unit)
                        measure.Add(unit);
                    if (item.Min is not null || item.Max is not null)
                        measure.Add($"{Format(item.Min)}..{Format(item.Max)}");
                    parts.Add(string.Join(' ', measure));
                    break;
                case ItemKind.Text:
                    parts.Add(item.Min is null && item.Max is null ? "text"
                        : item.Min == item.Max ? $"text {Format(item.Min)}" : $"text {Format(item.Min)}..{Format(item.Max)}");
                    break;
                case ItemKind.Scan:
                    parts.Add(item.Options.Count == 0 ? "scan" : "scan " + string.Join(" / ", item.Options.Select(ScanFormats.Name)));
                    break;
                case ItemKind.Date:
                    parts.Add(item.From is null && item.To is null ? "date" : $"date {item.From}..{item.To}");
                    break;
                case ItemKind.Photo:
                    parts.Add(item.Min is null && item.Max is null ? "photo" : $"photo {Format(item.Min)}..{Format(item.Max)}");
                    break;
                case ItemKind.OneOf:
                    parts.Add(string.Join(" / ", item.Options));
                    break;
                case ItemKind.ManyOf:
                    parts.Add("many of " + string.Join(" / ", item.Options));
                    break;
            }
            if (item.Expect.Count > 0)
                parts.Add("expect " + string.Join(" / ", item.Expect));
            if (item.Split is { } split)
                parts.Add(SplitText(split));
            if (item.Format is { } format)
                parts.Add((format.Expected ? "expect " : "") + (format.Kind == FormatKind.Like
                    ? "like " + string.Join(" / ", format.Written.Select(m => $"\"{m}\""))
                    : $"pattern \"{format.Pattern}\"" + (format.Description is { } description ? $" ({description})" : "")));
            if (item.List is { } list)
                parts.Add((list.Expected ? "expect from " : "from ") + list.Name);
            if (item.Check is { } check)
                parts.Add("check " + TextChecks.CheckDigits.First(c => c.Check == check).Name);
            if (item.Digits)
                parts.Add("digits");
            if (item.Capitals)
                parts.Add("capitals");
            if (item.SameAs is { } same)
                parts.Add("same as " + (definition.Find(same) is { } target
                    && definition.AllItems().Count(i => i.Label.Equals(target.Label, StringComparison.OrdinalIgnoreCase)) == 1 ? target.Label : same));
            foreach (var rule in item.Compare ?? [])
                parts.Add(rule.Relation switch
                {
                    KnownRelation.Same => "same as known " + rule.Field,
                    KnownRelation.AtLeast => "at least " + rule.Field,
                    _ => "at most " + rule.Field,
                } + (rule.By == 0 ? "" : $" {(rule.By < 0 ? '-' : '+')} {Format(Math.Abs(rule.By))}"));
            if (item.Updates is { } field)
                parts.Add("updates " + field);
            if (item.AcrossRuns)
                parts.Add("unique across runs");
            else if (item.Unique)
                parts.Add("unique");
            // a split scan is optional unless it says required
            if (item.Split is not null ? !item.Optional : item.Optional)
                parts.Add(item.Split is not null ? "required" : "optional");
            if (item.Key != ChecklistParser.KeyOf(item.Label))
                parts.Add("#" + item.Key);
            return string.Join(", ", parts);
        }

        // split by ";" into SSCC / - / Batch / ..., split GS1 into SSCC (00) / Batch (10)
        private string SplitText(Split split)
        {
            var how = split.Format switch
            {
                SplitFormat.Separated => "by " + SeparatorText(split.Separator!),
                SplitFormat.Pairs => $"by {SeparatorText(split.Separator!)} and {SeparatorText(split.Pair!)}",
                SplitFormat.Gs1 => "GS1",
                SplitFormat.DataIdentifiers => "DI",
                SplitFormat.Json => "JSON",
                SplitFormat.Url => "URL",
                _ => "by positions",
            };
            var into = split.Into.Select(p => p.Key is null ? "-" : p.Tag is null ? Name(p.Key) : $"{Name(p.Key)} ({p.Tag})");
            return $"split {how} into {string.Join(" / ", into)}{(split.Rest ? " / ..." : "")}";
        }

        private static string SeparatorText(string separator) =>
            ChecklistParser.Separators.FirstOrDefault(s => s.Separator == separator && s.Word is not ("semicolon" or "equals")).Word
            ?? (separator.Contains('"', StringComparison.Ordinal) ? $"'{separator}'" : $"\"{separator}\"");

        // "Seal intact is no" / "Temperature is not deviation"
        private string Reference(Condition condition)
        {
            var target = all.First(i => i.Key == condition.Of);
            return $"{Name(target.Key)} is {(condition.Not ? "not " : "")}{Values(condition, target)}";
        }

        // "no" / "damaged / rejected" / "1..5" / "deviation", with "not " for an own condition that is negated
        private static string Values(Condition condition, Item target)
        {
            var values = condition.Deviation ? "deviation"
                : condition.Ranged ? (condition.Min == condition.Max ? Format(condition.Min) : $"{Format(condition.Min)}..{Format(condition.Max)}")
                : string.Join(Or(condition.Values), condition.Values);
            return condition.Of is null && condition.Not ? "not " + values : values;
        }

        // a question as a condition or a repeat names it: its text when no other question reads the same, else its key
        private string Name(string key)
        {
            var target = all.First(i => i.Key == key);
            return all.Count(i => i.Label.Equals(target.Label, StringComparison.OrdinalIgnoreCase) && i.Kind is not (ItemKind.Group or ItemKind.Repeat)) == 1
                ? target.Label
                : key;
        }

        // "damaged or rejected", as people say it; "a / b" when an option itself holds " or "
        private static string Or(IReadOnlyList<string> values) =>
            values.Any(v => v.Contains(" or ", StringComparison.OrdinalIgnoreCase)) ? " / " : " or ";

        private void Line(int indent, string line) => text.Append(' ', indent).Append(line).Append('\n');

        private static IEnumerable<string> Lines(string? text) => text is null ? [] : text.Split('\n');

        private static string Format(decimal? number) => number?.ToString(CultureInfo.InvariantCulture) ?? "";
    }
}
