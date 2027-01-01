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
/// <param name="ItemCount">How many questions the text has (with the ones conditions and repeats hold, each once).</param>
public sealed record ParseResult(ChecklistDefinition? Definition, IReadOnlyList<Diagnostic> Diagnostics, int ItemCount);

/// <summary>
/// Reads the checklist language (docs/checklist-language.md, the description in <c>language.md</c>): one question per line,
/// <c>Question: kind</c>; <c># headings</c> start sections; <c>&gt; lines</c> are notes; indented below a question,
/// <c>If no:</c> shows questions for its answers; <c>If Seal intact is no:</c> looks at another question's answer, anywhere;
/// <c>For each pallet:</c> asks its questions once per pallet. Deterministic and without reflection.
/// </summary>
public static partial class ChecklistParser
{
    /// <summary>The longest key an item may have.</summary>
    public const int MaxKeyLength = 60;

    /// <summary>The longest label an item may have.</summary>
    public const int MaxLabelLength = 300;

    /// <summary>How deep repeats may go: a repeat in a repeat in a repeat.</summary>
    public const int MaxRepeatDepth = 3;

    /// <summary>Reads a checklist's text.</summary>
    /// <param name="source">The text.</param>
    /// <returns>The definition and the mistakes.</returns>
    public static ParseResult Parse(string source) => new Reader(source).Read();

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
    private static partial Regex Range();

    [GeneratedRegex(@"^-?\d+(?:\.\d+)?$")]
    private static partial Regex Plain();

    [GeneratedRegex(@"^#[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex KeyPart();

    [GeneratedRegex(@"^split\s+(?:by\s+(?<positions>positions?)|by\s+(?<sep>""[^""]+""|'[^']+'|[a-z]+)(?:\s+and\s+(?<pair>""[^""]+""|'[^']+'|[a-z]+))?|(?<format>gs1|di|data identifiers|json|url))\s+into\s+(?<into>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SplitBy();

    [GeneratedRegex(@"^(?<name>.+?)\s*\((?<tag>[^()]+)\)$")]
    private static partial Regex Tagged();

    [GeneratedRegex(@"^(?<from>[1-9]\d*)(?:-(?<to>[1-9]\d*)?)?$")]
    private static partial Regex Positions();

    [GeneratedRegex(@"^(?<expect>expect\s+)?(?<how>like|pattern)\s+(?<rest>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex FormatPart();

    [GeneratedRegex(@"^""(?<pattern>[^""]*)""\s*(?:\((?<description>[^()]*)\))?$")]
    private static partial Regex PatternText();

    [GeneratedRegex(@"^(?<from>today(?:[+-]\d{1,4})?|\d{4}-\d{2}-\d{2})?\.\.(?<to>today(?:[+-]\d{1,4})?|\d{4}-\d{2}-\d{2})?$", RegexOptions.IgnoreCase)]
    private static partial Regex DayRange();

    [GeneratedRegex(@"^reference\s+is\s+(?<spec>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenceLine();

    // without a colon: "Asset is clean: yes / no" stays a question
    [GeneratedRegex(@"^asset\s+is\s+(?<spec>[^:]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex AssetLine();

    [GeneratedRegex(@"^(?<type>[^,]+?)\s*(?:,\s*show\s+(?<show>.+))?$", RegexOptions.IgnoreCase)]
    private static partial Regex AssetText();

    // at least Mileage, at most Mileage + 5000, same as known Licence plate
    [GeneratedRegex(@"^(?:at\s+(?<how>least|most)(?:\s+(?<field>.+?)(?:\s+(?<sign>[+-])\s*(?<by>\d+(?:\.\d+)?))?)?|(?<how>same)\s+as\s+known(?:\s+(?<field>.+))?)$", RegexOptions.IgnoreCase)]
    private static partial Regex KnownPart();

    [GeneratedRegex(@"\s+/\s+")]
    private static partial Regex SpacedSlash();

    [GeneratedRegex(@"^(?<label>.+?)\s*:\s*(?<measure>(?:count|sum|average|lowest|min|highest|max|total|shortest|longest|time)\s.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SummaryText();

    [GeneratedRegex(@"^(?:count|sum)\s+of\s+(?:the\s+)?deviations$", RegexOptions.IgnoreCase)]
    private static partial Regex DeviationsMeasure();

    [GeneratedRegex(@"^(?<how>count|sum|average|lowest|min|highest|max)\s+of\s+(?<of>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex OfMeasure();

    [GeneratedRegex(@"^(?:(?<how>total|average|shortest|longest)\s+)?time\s+from\s+(?<between>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TimeMeasure();

    [GeneratedRegex(@"^\d{0,3}[A-Z]$")]
    private static partial Regex Identifier();

    // a separator written as a word: what a comma in the spec (which separates its parts) or a quote can't say
    internal static readonly (string Word, string Separator)[] Separators =
        [("semicolon", ";"), ("comma", ","), ("tab", "\t"), ("pipe", "|"), ("space", " "), ("newline", "\n"), ("colon", ":"), ("equals", "="), ("gs", "\u001d")];

    [GeneratedRegex(@"\s*/\s*")]
    private static partial Regex Slash();

    [GeneratedRegex(@"\s+or\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Or();

    [GeneratedRegex(@"^for each\s+(?<noun>.+?)(?:\s+in\s+(?<of>.+?))?(?<rows>\s*,\s*as many as needed)?\s*:$", RegexOptions.IgnoreCase)]
    private static partial Regex ForEach();

    [GeneratedRegex(@"^(?<of>.+?)\s+is\s+(?<not>not\s+)?(?<values>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex IsLine();

    private static decimal Number(string text) =>
        decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private sealed class Reader(string source)
    {
        private readonly List<Diagnostic> diagnostics = [];
        private readonly HashSet<string> keys = new(StringComparer.Ordinal);
        private readonly List<SectionBuilder> sections = [];
        // the questions so far, in order: what an If … is …: may look at
        private readonly List<ItemBuilder> questions = [];
        private readonly List<Node> blocks = [];
        private SectionBuilder? section;
        private ItemBuilder? reference;
        private AssetUse? asset;
        private readonly List<ItemBuilder> damages = [];
        private int assetLine;
        // the summary's lines as written, resolved once the whole checklist is read; the block's line and indentation while in it
        private readonly List<(string Text, int Line)> summary = [];
        private int? summaryLine;
        private int? inSummary;
        private int count;

        public ParseResult Read()
        {
            var lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            // the open questions and blocks by indentation: the last entry is where an indented line belongs
            var stack = new List<Node>();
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

                if (inSummary is { } block && indent > block)
                {
                    summary.Add((line, number));
                    continue;
                }
                inSummary = null;
                if (line.Equals("Summary:", StringComparison.OrdinalIgnoreCase))
                {
                    StartSummary(indent, number);
                    stack.RemoveAll(n => n.Indent >= indent);
                    continue;
                }

                if (line.StartsWith('>'))
                {
                    Note(line[1..].Trim(), indent, stack, number);
                    continue;
                }

                while (stack.Count > 0 && stack[^1].Indent >= indent)
                    stack.RemoveAt(stack.Count - 1);
                var parent = stack.Count > 0 ? stack[^1] : null;

                if (line.StartsWith('#'))
                {
                    Heading(line.TrimStart('#').Trim(), indent, parent, stack, number);
                    continue;
                }

                if (line.EndsWith(':') && line.StartsWith("if ", StringComparison.OrdinalIgnoreCase))
                {
                    if (If(line[3..^1].Trim(), indent, parent, number) is { } node)
                        stack.Add(node);
                    continue;
                }

                if (line.EndsWith(':') && line.StartsWith("for each ", StringComparison.OrdinalIgnoreCase))
                {
                    if (For(line, indent, parent, number) is { } node)
                        stack.Add(node);
                    continue;
                }

                if (ReferenceLine().Match(line) is { Success: true } referenceLine)
                {
                    StartReference(referenceLine.Groups["spec"].Value.Trim(), indent, parent, number);
                    continue;
                }

                if (AssetLine().Match(line) is { Success: true } assetText)
                {
                    StartAsset(assetText.Groups["spec"].Value.Trim(), indent, parent, number);
                    continue;
                }

                if (parent is { Question: not null })
                {
                    Error(number, "A line indented below a question starts with If …: (questions for some answers) or > (a note).");
                    continue;
                }
                var item = Question(line, number);
                if (item is null)
                    continue;
                Place(parent, item);
                if (item.Kind == ItemKind.Damages)
                {
                    // no answer of its own, so nothing looks at it; its note goes to the questions in its place
                    damages.Add(item);
                    stack.Add(new Node(indent, number) { Question = item, Scope = item.Scope });
                    continue;
                }
                questions.Add(item);
                stack.Add(new Node(indent, number) { Question = item, Scope = item.Scope });
            }

            if (count == 0 && diagnostics.Count == 0)
                Error(1, "A checklist needs at least one question: Delivery note number: text.");
            Splits();
            SameAs();
            Updates();
            Damages();
            var measured = Measures();
            // unique across runs: in a For each, the pallets of the run differ too
            foreach (var across in questions.Where(q => q.AcrossRuns && q.Scope.Count > 0))
                across.Unique = true;
            foreach (var single in questions.Where(q => q.Unique && !q.AcrossRuns && q.Scope.Count == 0))
                Error(single.Line, $"\"{single.Label}\" is asked once, so it is unique anyway: unique belongs to a question in a For each (each pallet's SSCC).");
            foreach (var empty in sections.Where(s => s.Items.Count == 0 && s.Text is null && s.Title.Length > 0))
                Error(empty.Line, $"The section \"{empty.Title}\" has no question.");
            foreach (var block in blocks.Where(b => !b.Filled))
                Error(block.Line, block.Repeat is not null
                    ? "For each …: needs at least one question indented below it."
                    : "If …: needs at least one question indented below it.");

            var ordered = diagnostics.OrderBy(d => d.Line).ToList();
            var definition = ordered.Count == 0
                ? new ChecklistDefinition(sections.Select(s => new Section(s.Title, s.Text, s.Items.Select(b => b.Build()).ToList(), s.When)).ToList(),
                    reference?.Build(), measured.Count > 0 ? measured : null, asset)
                : null;
            return new ParseResult(definition, ordered, count);
        }

        private void Error(int line, string message) => diagnostics.Add(new Diagnostic(line, message));

        // Summary: what the report calculates, once, not indented; its lines are indented below it
        private void StartSummary(int indent, int line)
        {
            inSummary = indent;
            if (indent > 0)
                Error(line, "Summary: stands on its own line, not indented.");
            else if (summaryLine is { } first)
                Error(line, $"The summary is written once already, on line {first}: put its lines together.");
            summaryLine ??= line;
        }

        // Total weight: sum of Weight / Pallets: count of pallets / Dock to rack: time from Dock scan to Rack scan
        private List<SummaryLine> Measures()
        {
            var measured = new List<SummaryLine>();
            foreach (var (text, line) in summary)
            {
                var match = SummaryText().Match(text);
                if (match.Success && match.Groups["label"].Length > MaxLabelLength)
                    Error(line, $"A line of the summary has at most {MaxLabelLength} characters before the colon.");
                else if (match.Success && MeasureOf(match.Groups["measure"].Value.Trim(), line) is var (measure, of, to))
                    measured.Add(new SummaryLine(match.Groups["label"].Value.Trim(), measure, of, to, line));
                else if (!diagnostics.Any(d => d.Line == line))
                    Error(line, "A line of the summary says what is calculated: Total weight: sum of Weight (count, sum, average, lowest or highest of a question), Deviations: count of deviations, Dock to rack: time from Dock scan to Rack scan.");
            }
            if (summaryLine is { } start && summary.Count == 0)
                Error(start, "Summary: needs at least one line indented below it: Total weight: sum of Weight.");
            return measured;
        }

        // null after an error, or when the text is no measure at all
        private (Measure Measure, string? Of, string? To)? MeasureOf(string text, int line)
        {
            if (DeviationsMeasure().IsMatch(text))
                return (Measure.Deviations, null, null);
            if (TimeMeasure().Match(text) is { Success: true } time)
                return TimeOf(time.Groups["how"].Value.ToLowerInvariant(), time.Groups["between"].Value, line);
            if (OfMeasure().Match(text) is not { Success: true } match)
                return null;
            var how = match.Groups["how"].Value.ToLowerInvariant();
            var name = match.Groups["of"].Value.Trim();
            // the things a For each asks about: count of pallets
            if (how == "count" && blocks.Select(b => b.Repeat).OfType<ItemBuilder>().FirstOrDefault(r => IsNoun(r, name)) is { } repeat)
                return repeat.Repeat!.Source == RepeatSource.Count ? (Measure.Sum, repeat.Repeat.Of, null) : (Measure.Count, repeat.Key, null);
            if (Single(name, line) is not { } target)
                return null;
            var number = target.Kind is ItemKind.Number or ItemKind.Count;
            // a count's answer is the number itself
            if (how == "count")
                return (target.Kind == ItemKind.Count ? Measure.Sum : Measure.Count, target.Key, null);
            if (!number)
            {
                Error(line, $"\"{target.Label}\" is no number: {how} of takes a number or a count.");
                return null;
            }
            return (how switch
            {
                "sum" => Measure.Sum,
                "average" => Measure.Average,
                "lowest" or "min" => Measure.Lowest,
                _ => Measure.Highest,
            }, target.Key, null);
        }

        private static bool IsNoun(ItemBuilder repeat, string name) =>
            new[] { repeat.Label, repeat.Label + "s", repeat.Label + "es", repeat.Key! }.Contains(name, StringComparer.OrdinalIgnoreCase);

        // the two questions of a time: split at the " to " that leaves a question on both sides (a question may hold " to ")
        private (Measure Measure, string? Of, string? To)? TimeOf(string how, string between, int line)
        {
            var at = between.IndexOf(" to ", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                Error(line, "A time is between two questions: time from Dock scan to Rack scan.");
                return null;
            }
            for (var i = at; i >= 0; i = between.IndexOf(" to ", i + 1, StringComparison.OrdinalIgnoreCase))
            {
                if (Matching(between[..i].Trim()).Count > 0 && Matching(between[(i + 4)..].Trim()).Count > 0)
                {
                    at = i;
                    break;
                }
            }
            if (Single(between[..at].Trim(), line) is not { } from || Single(between[(at + 4)..].Trim(), line) is not { } to)
                return null;
            if (ReferenceEquals(from, to))
            {
                Error(line, "A time is between two different questions: time from Dock scan to Rack scan.");
                return null;
            }
            if (new[] { from, to }.FirstOrDefault(q => q.Kind == ItemKind.Photo) is { } photo)
            {
                Error(line, $"\"{photo.Label}\" takes photos: a time is between two answers.");
                return null;
            }
            var (outer, inner) = from.Scope.Count <= to.Scope.Count ? (from, to) : (to, from);
            if (outer.Scope.Where((r, i) => !ReferenceEquals(r, inner.Scope[i])).Any())
            {
                Error(line, $"\"{from.Label}\" and \"{to.Label}\" are asked in different For each, so no two answers belong together.");
                return null;
            }
            return (how switch
            {
                "total" => Measure.TotalTime,
                "average" => Measure.AverageTime,
                "shortest" => Measure.ShortestTime,
                "longest" => Measure.LongestTime,
                _ => Measure.Time,
            }, from.Key, to.Key);
        }

        private List<ItemBuilder> Matching(string name)
        {
            var byLabel = questions.Where(q => q.Label.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            return byLabel.Count > 0 ? byLabel : questions.Where(q => q.Key == name).ToList();
        }

        private ItemBuilder? Single(string name, int line)
        {
            var matches = Matching(name);
            if (matches.Count == 1)
                return matches[0];
            Error(line, matches.Count == 0
                ? $"No question reads \"{name}\": write its text as it is written (or its key)."
                : $"Several questions read \"{name}\": name one by its key ({string.Join(", ", matches.Select(m => m.Key))}).");
            return null;
        }

        // Reference is like "LS-99999": what the start form's reference looks like, once, not indented
        private void StartReference(string spec, int indent, Node? parent, int line)
        {
            if (indent > 0 || parent is not null)
            {
                Error(line, "Reference is …: stands on its own line, not indented: Reference is like \"LS-99999\".");
                return;
            }
            if (reference is not null)
            {
                Error(line, $"The reference is described once already, on line {reference.Line}.");
                return;
            }
            var builder = new ItemBuilder("Reference", line) { Key = "reference" };
            var first = spec.Split([' ', ','], 2)[0].ToLowerInvariant();
            if (!Spec(builder, first is "text" or "scan" ? spec : "text, " + spec, line))
                return;
            if (builder.Kind is not (ItemKind.Text or ItemKind.Scan) || builder.Optional || builder.Unique || builder.Split is not null || builder.Updates is not null || builder.Compare.Count > 0
                || builder.SameAsName is not null || builder.Key != "reference" || builder.Format is { Expected: true })
            {
                Error(line, "The reference takes what a text takes: like, pattern, a length (text 6..12), check …, digits, capitals; it is refused otherwise, so nothing is only expected.");
                return;
            }
            reference = builder;
        }

        // Asset is Trailer, show Mileage / Remarks: what the checklist is about, once, not indented. Whether there is such a type
        // with these fields is known when a run starts: an admin changes them in the app
        private void StartAsset(string spec, int indent, Node? parent, int line)
        {
            if (indent > 0 || parent is not null)
            {
                Error(line, "Asset is …: stands on its own line, not indented: Asset is Trailer.");
                return;
            }
            if (asset is not null)
            {
                Error(line, $"The asset is named once already, on line {assetLine}: a checklist is about one.");
                return;
            }
            var match = AssetText().Match(spec);
            var show = match.Groups["show"] is { Success: true } named ? SpacedSlash().Split(named.Value.Trim()) : null;
            if (!match.Success || show?.Any(s => s.Length == 0 || s.Contains(',', StringComparison.Ordinal)) == true)
            {
                Error(line, "Say the asset's type, and after show the fields the worker sees: Asset is Trailer, or Asset is Trailer, show Mileage / Remarks. (A question about it takes a colon: Asset is clean: yes / no.)");
                return;
            }
            if (show is not null && show.GroupBy(s => s, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            {
                Error(line, $"The field {twice.Key} is there twice.");
                return;
            }
            asset = new AssetUse(match.Groups["type"].Value.Trim(), show);
            assetLine = line;
        }

        // > a note: below a heading the section's text, indented below a question its hint
        private void Note(string text, int indent, List<Node> stack, int line)
        {
            var question = stack.LastOrDefault(n => n.Question is not null && n.Indent < indent)?.Question;
            if (question is null && section is { Items.Count: 0 } && stack.All(n => n.Sections))
            {
                section.Text = section.Text is null ? text : section.Text + "\n" + text;
                return;
            }
            question ??= stack.LastOrDefault(n => n.Question is not null)?.Question;
            if (question is null)
            {
                Error(line, "A note (> …) goes right below a heading, or indented below a question.");
                return;
            }
            question.Hint = question.Hint is null ? text : question.Hint + "\n" + text;
        }

        private void Heading(string title, int indent, Node? parent, List<Node> stack, int line)
        {
            if (title.Length == 0)
            {
                Error(line, "A heading needs a title: # Arrival.");
                return;
            }
            if (indent == 0)
            {
                stack.Clear();
                section = new SectionBuilder(title, null) { Line = line };
                sections.Add(section);
                return;
            }
            // a section only for some answers: right inside an If at the beginning of a line
            if (parent is { Indent: 0, Condition: not null, Owner: null, Group: null })
            {
                parent.Sections = true;
                parent.Filled = true;
                section = new SectionBuilder(title, parent.Condition) { Line = line };
                sections.Add(section);
                return;
            }
            Error(line, "A heading starts at the beginning of the line, or right inside an If …: at the beginning of a line.");
        }

        // where a question, a group or a repeat goes below parent
        private void Place(Node? parent, ItemBuilder item)
        {
            if (parent is null || parent.Sections)
            {
                section ??= AddUntitled();
                section.Items.Add(item);
                section.Last = item;
                item.Scope = [];
                return;
            }
            parent.Filled = true;
            parent.Last = item;
            item.Scope = parent.Scope;
            if (parent.Owner is { } owner)
            {
                item.When = parent.Condition;
                owner.Children.Add(item);
            }
            else if (parent.Repeat is { } repeat)
            {
                repeat.Children.Add(item);
            }
            else if (parent.Condition is { } condition)
            {
                // an If at the level of the questions: a group, made with its first question
                if (parent.Group is null)
                {
                    parent.Group = new ItemBuilder(parent.Label, parent.Line) { Kind = ItemKind.Group, Key = GroupKey(parent.Label), When = condition };
                    Place(parent.Above, parent.Group);
                    item.Scope = parent.Scope;
                }
                parent.Group.Children.Add(item);
            }
        }

        private SectionBuilder AddUntitled()
        {
            var untitled = new SectionBuilder("", null);
            sections.Add(untitled);
            return untitled;
        }

        // a group's key: not answered, only unique ("if-seal-intact-is-no")
        private string GroupKey(string label)
        {
            var key = "if-" + KeyOf(label);
            var unique = key;
            for (var n = 2; !keys.Add(unique); n++)
                unique = $"{key}-{n}";
            return unique;
        }

        // If no: / If damaged or rejected: below a question; If Seal intact is no: anywhere
        private Node? If(string text, int indent, Node? parent, int line)
        {
            if (text.Length == 0)
            {
                Error(line, "Say which answers: If no: below a question, or If Seal intact is no:.");
                return null;
            }
            var scope = parent?.Scope ?? [];
            var reference = IsLine().Match(text);
            if (reference.Success)
            {
                var target = Find(reference.Groups["of"].Value.Trim(), scope, line);
                if (target is null)
                    return null;
                var condition = Condition(target, reference.Groups["values"].Value.Trim(), reference.Groups["not"].Success, line, target.Key);
                if (condition is null)
                    return null;
                var node = new Node(indent, line) { Condition = condition, Label = text, Above = parent, Scope = scope, Owner = parent?.Question };
                blocks.Add(node);
                return node;
            }
            if (parent?.Question is not { } owner)
            {
                Error(line, "If …: below a question looks at its answer (If no:). Elsewhere, say which question: If Seal intact is no:.");
                return null;
            }
            var not = text.StartsWith("not ", StringComparison.OrdinalIgnoreCase);
            var own = Condition(owner, not ? text[4..].Trim() : text, not, line, null);
            if (own is null)
                return null;
            var block = new Node(indent, line) { Condition = own, Owner = owner, Label = text, Above = parent, Scope = scope };
            blocks.Add(block);
            return block;
        }

        // the question a condition or a repeat names: by its text (case aside) or its key, written above, outside repeats it
        // isn't in
        private ItemBuilder? Find(string name, IReadOnlyList<ItemBuilder> scope, int line)
        {
            var byLabel = questions.Where(q => q.Label.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            var matches = byLabel.Count > 0 ? byLabel : questions.Where(q => q.Key == name).ToList();
            if (matches.Count == 0)
            {
                Error(line, $"No question above reads \"{name}\". Write its text as above it (or its key), and put this line below it.");
                return null;
            }
            if (matches.Count > 1)
            {
                Error(line, $"Several questions read \"{name}\": name one by its key ({string.Join(", ", matches.Select(m => m.Key))}).");
                return null;
            }
            var target = matches[0];
            if (target.Scope.Count > scope.Count || target.Scope.Where((r, i) => !ReferenceEquals(r, scope[i])).Any())
            {
                Error(line, $"\"{target.Label}\" is asked for each {target.Scope[^1].Label}: look at it only inside that For each.");
                return null;
            }
            return target;
        }

        private Condition? Condition(ItemBuilder target, string text, bool not, int line, string? of)
        {
            if (text.Length == 0)
            {
                Error(line, "Say which answers: If no:, If damaged or rejected:.");
                return null;
            }
            if (text.Equals("deviation", StringComparison.OrdinalIgnoreCase) || text.Equals("a deviation", StringComparison.OrdinalIgnoreCase))
            {
                if (target.Kind is ItemKind.Check or ItemKind.Text or ItemKind.Scan or ItemKind.Photo or ItemKind.Date or ItemKind.ManyOf
                    || (target.Compare.Count == 0 && ((target.Kind is ItemKind.YesNo or ItemKind.OneOf && target.Expect.Count == 0)
                        || (target.Kind is ItemKind.Number or ItemKind.Count && target.Min is null && target.Max is null))))
                {
                    Error(line, $"\"{target.Label}\" expects no answer, so it has no deviation: give it a range (2..8) or expect.");
                    return null;
                }
                return new Condition([], true, of, not);
            }
            switch (target.Kind)
            {
                case ItemKind.Number or ItemKind.Count:
                {
                    var range = Range().Match(text);
                    if (range.Success && text != "..")
                    {
                        decimal? min = range.Groups[1].Success ? Number(range.Groups[1].Value) : null;
                        decimal? max = range.Groups[2].Success ? Number(range.Groups[2].Value) : null;
                        return new Condition([], false, of, not, min, max);
                    }
                    if (Plain().IsMatch(text))
                        return new Condition([], false, of, not, Number(text), Number(text));
                    Error(line, $"\"{target.Label}\" is a number: If 0:, If 1..5:, If 10..: or If deviation:.");
                    return null;
                }
                case ItemKind.YesNo or ItemKind.OneOf or ItemKind.ManyOf:
                {
                    var options = target.Kind == ItemKind.YesNo ? ["yes", "no"] : target.Options;
                    var values = Choose(text, options);
                    var shown = new List<string>();
                    foreach (var value in values)
                    {
                        var option = options.FirstOrDefault(o => o.Equals(value, StringComparison.OrdinalIgnoreCase));
                        if (option is null)
                        {
                            Error(line, target.Kind == ItemKind.YesNo
                                ? $"\"{target.Label}\" is answered yes or no: If yes: or If no:."
                                : $"\"{value}\" is no option of \"{target.Label}\" ({string.Join(" / ", options)}).");
                            return null;
                        }
                        shown.Add(option);
                    }
                    return new Condition(shown.Distinct(StringComparer.Ordinal).ToList(), false, of, not);
                }
                default:
                    Error(line, $"An If can look at a yes / no, a choice, a number or a count; \"{target.Label}\" is none of these.");
                    return null;
            }
        }

        // "a or b", "a / b": split at slashes, then at " or " unless the piece is an option itself (an option may hold " or ")
        private static List<string> Choose(string text, IReadOnlyList<string> options) =>
            Slash().Split(text).Select(v => v.Trim()).Where(v => v.Length > 0)
                .SelectMany(v => options.Any(o => o.Equals(v, StringComparison.OrdinalIgnoreCase))
                    ? [v]
                    : Or().Split(v).Select(w => w.Trim()).Where(w => w.Length > 0))
                .ToList();

        // For each pallet: / For each pallet in Pallets received: / For each pallet, as many as needed:
        private Node? For(string line, int indent, Node? parent, int number)
        {
            var match = ForEach().Match(line);
            if (!match.Success)
            {
                Error(number, "Write For each pallet: (or For each document in Documents:).");
                return null;
            }
            if (parent?.Question is not null)
            {
                Error(number, "For each …: goes at the level of the questions, or inside an If …: — not right below a question.");
                return null;
            }
            var scope = parent?.Scope ?? [];
            if (scope.Count >= MaxRepeatDepth)
            {
                Error(number, $"A For each goes at most {MaxRepeatDepth} deep.");
                return null;
            }
            var noun = match.Groups["noun"].Value.Trim();
            var key = KeyOf(noun);
            if (key.Length == 0 || noun.Length > MaxLabelLength)
            {
                Error(number, "Say what is repeated: For each pallet:.");
                return null;
            }
            if (!keys.Add(key))
            {
                Error(number, $"Two things have the key \"{key}\": name this For each differently.");
                return null;
            }
            Repeat repeat;
            if (match.Groups["rows"].Success)
            {
                repeat = new Repeat(RepeatSource.Rows, null, noun);
            }
            else if (match.Groups["of"].Success)
            {
                var source = Find(match.Groups["of"].Value.Trim(), scope, number);
                if (source is null)
                    return null;
                if (Source(source) is not { } kind)
                {
                    Error(number, $"For each … in \"{source.Label}\": that question must be a count or a choice.");
                    return null;
                }
                repeat = new Repeat(kind, source.Key, noun);
            }
            else
            {
                // the question right above, at the same level, when it is a count or a choice; rows the worker adds otherwise
                var above = parent is null || parent.Sections ? section?.Last : parent.Last;
                repeat = above is not null && Source(above) is { } kind
                    ? new Repeat(kind, above.Key, noun)
                    : new Repeat(RepeatSource.Rows, null, noun);
            }
            var item = new ItemBuilder(noun, number) { Kind = ItemKind.Repeat, Key = key, Repeat = repeat };
            Place(parent, item);
            var node = new Node(indent, number) { Repeat = item, Scope = [.. item.Scope, item], Above = parent };
            blocks.Add(node);
            if (repeat.Source == RepeatSource.Rows)
                count++;
            return node;
        }

        private static RepeatSource? Source(ItemBuilder item) => item.Kind switch
        {
            ItemKind.Count => RepeatSource.Count,
            ItemKind.OneOf or ItemKind.ManyOf => RepeatSource.Choices,
            _ => null,
        };

        // the colon that ends a question's text: the last one outside "…" (split by ";" and ":"), or the last one when the
        // quotes don't pair up
        private static int LastColon(string content)
        {
            var colon = -1;
            var quoted = false;
            for (var i = 0; i < content.Length; i++)
            {
                if (content[i] == '"')
                    quoted = !quoted;
                else if (content[i] == ':' && !quoted)
                    colon = i;
            }
            return quoted ? content.LastIndexOf(':') : colon;
        }

        // Question: kind, more … / a line without a colon: a tick
        private ItemBuilder? Question(string content, int line)
        {
            if (content.StartsWith("- ", StringComparison.Ordinal))
            {
                Error(line, "A question is written without a dash in front: Seal intact: yes / no.");
                return null;
            }
            if (content.EndsWith(':'))
            {
                Error(line, "A line ending in a colon starts If …: or For each …:. For a question, say what is asked after the colon: Seal number: text.");
                return null;
            }
            var colon = LastColon(content);
            var label = colon < 0 ? content : content[..colon].Trim();
            var spec = colon < 0 ? null : content[(colon + 1)..].Trim();
            if (label.Length == 0)
            {
                Error(line, "A question needs a text the worker reads: Seal intact: yes / no.");
                return null;
            }
            if (label.Length > MaxLabelLength)
            {
                Error(line, $"A question has at most {MaxLabelLength} characters; put more into a note (> …) below it.");
                return null;
            }
            var item = new ItemBuilder(label, line);
            if (spec is not null && !Spec(item, spec, line))
                return null;
            item.Key ??= KeyOf(label);
            if (item.Key.Length == 0)
            {
                Error(line, "This question's text gives no key (it has no letter or digit): give one, e.g. : text, #plate.");
                return null;
            }
            if (!keys.Add(item.Key))
            {
                Error(line, $"Two questions have the key \"{item.Key}\": change a text, or give one its own key, e.g. : text, #{item.Key}-2.");
                return null;
            }
            count++;
            return item;
        }

        // text / number °C 2..8, optional / ok / damaged, expect ok / many of a / b, #key: returns false after an error
        private bool Spec(ItemBuilder item, string spec, int line)
        {
            var parts = Parts(spec);
            var typed = false;
            var required = false;
            string? expect = null;
            foreach (var part in parts)
            {
                var lower = part.ToLowerInvariant();
                if (lower == "optional")
                {
                    item.Optional = true;
                    continue;
                }
                if (lower == "required")
                {
                    required = true;
                    continue;
                }
                if (lower == "unique")
                {
                    item.Unique = true;
                    continue;
                }
                if (Regex.IsMatch(lower, @"^unique\s+across\s+runs$"))
                {
                    item.AcrossRuns = true;
                    continue;
                }
                if (lower is "digits" or "capitals")
                {
                    if (lower == "digits")
                        item.Digits = true;
                    else
                        item.Capitals = true;
                    continue;
                }
                if (KnownPart().Match(part) is { Success: true } known)
                {
                    if (!Known(item, known, line))
                        return false;
                    continue;
                }
                if (lower.StartsWith("same as ", StringComparison.Ordinal))
                {
                    item.SameAsName = part[8..].Trim();
                    if (item.SameAsName.Length == 0)
                    {
                        Error(line, "Say which question it is the same as: same as SSCC.");
                        return false;
                    }
                    continue;
                }
                if (lower == "updates" || lower.StartsWith("updates ", StringComparison.Ordinal))
                {
                    if (part.Length < 9 || item.Updates is not null)
                    {
                        Error(line, "Say which field of the asset the answer updates, one per question: updates Mileage.");
                        return false;
                    }
                    item.Updates = part[8..].Trim();
                    continue;
                }
                if (lower.StartsWith("check ", StringComparison.Ordinal))
                {
                    var name = lower[6..].Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
                    item.Check = TextChecks.CheckDigits.Select(c => c.Check).FirstOrDefault(c => c == name);
                    if (item.Check is null)
                    {
                        Error(line, $"\"{part[6..].Trim()}\" is no check digit: check GS1, check ISO 6346 (containers) or check IBAN.");
                        return false;
                    }
                    continue;
                }
                if (FormatPart().Match(part) is { Success: true } formatPart)
                {
                    if (item.Format is not null)
                    {
                        Error(line, "A question has one format: like \"AA-9999\" / \"AAA-999\", or one pattern.");
                        return false;
                    }
                    item.Format = FormatOf(formatPart, line);
                    if (item.Format is null)
                        return false;
                    continue;
                }
                if (Regex.Match(part, @"^(?<expect>expect\s+)?from(\s+(?<name>.*))?$", RegexOptions.IgnoreCase) is { Success: true } fromList)
                {
                    var name = fromList.Groups["name"].Value.Trim();
                    if (name.Length == 0)
                    {
                        Error(line, "Say which value list the answers come from: from Carriers.");
                        return false;
                    }
                    if (item.List is not null)
                    {
                        Error(line, "A question takes its answers from one value list.");
                        return false;
                    }
                    item.List = new ValueList(name, fromList.Groups["expect"].Success);
                    continue;
                }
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
                if (lower.StartsWith("split ", StringComparison.Ordinal))
                {
                    if (!SplitSpec(item, part, line))
                        return false;
                    continue;
                }
                if (lower.StartsWith("expect ", StringComparison.Ordinal))
                {
                    expect = part[7..].Trim();
                    if (expect.Length == 0)
                    {
                        Error(line, "Say which answer is expected: expect yes.");
                        return false;
                    }
                    continue;
                }
                if (typed)
                {
                    Error(line, $"\"{part}\" is not understood here. After the kind come optional, expect … or #key: yes / no, expect yes, optional.");
                    return false;
                }
                typed = true;
                if (!Kind(item, part, line))
                    return false;
            }
            if (!typed && parts.Count > 0)
                item.Kind = ItemKind.Check;
            if (required && item.Optional)
            {
                Error(line, "A question is optional or required, not both.");
                return false;
            }
            // a scan that fills other questions is a helper: those questions are required, the code itself only when it says so
            if (item.Split is not null && !required)
                item.Optional = true;
            if (item.AcrossRuns && item.Unique)
            {
                Error(line, "unique across runs says unique already: write one of them.");
                return false;
            }
            if ((item.Unique || item.AcrossRuns) && item.Kind is not (ItemKind.Text or ItemKind.Scan or ItemKind.Number or ItemKind.Count or ItemKind.Date))
            {
                Error(line, "Only a text, a scan, a number, a count or a date is unique: SSCC: scan, unique.");
                return false;
            }
            if (item.SameAsName is not null && item.Kind is not (ItemKind.Text or ItemKind.Scan or ItemKind.Number or ItemKind.Count or ItemKind.Date))
            {
                Error(line, "Only a text, a scan, a number, a count or a date is the same as another answer: SSCC on the paper: text, same as SSCC.");
                return false;
            }
            if (item.Compare.Count > 0 && !Compares(item, expect, line))
                return false;
            if (item.Kind == ItemKind.Damages && (parts.Count > 1 && parts.Any(p => !p.StartsWith('#') && !p.Equals("damages", StringComparison.OrdinalIgnoreCase))))
            {
                Error(line, "damages takes nothing more: Damage on the trailer: damages.");
                return false;
            }
            if (item.Updates is not null && item.Kind is (ItemKind.Check or ItemKind.ManyOf or ItemKind.Photo))
            {
                Error(line, "A tick, photos and many of update no field: updates goes with yes / no, a number, a count, a text, a scan, a date or one of some choices.");
                return false;
            }
            if (item.List is not null && item.Kind is not (ItemKind.Text or ItemKind.Scan))
            {
                Error(line, "Only a text or a scan takes its answers from a value list: Carrier: text from Carriers.");
                return false;
            }
            if ((item.Format is not null || item.Check is not null || item.Digits || item.Capitals) && item.Kind is not (ItemKind.Text or ItemKind.Scan))
            {
                Error(line, "Only a text or a scan takes a format, a check digit, digits or capitals: Trailer: text, like \"AA-9999\".");
                return false;
            }
            if (item.Split is not null && item.Kind != ItemKind.Scan)
            {
                Error(line, "Only a scan splits its code into other questions: scan QR code, split by \";\" into SSCC / Batch.");
                return false;
            }
            if (expect is not null)
            {
                switch (item.Kind)
                {
                    case ItemKind.YesNo:
                        var lowered = Choose(expect, ["yes", "no"]).Select(e => e.ToLowerInvariant()).ToList();
                        if (lowered.Any(e => e is not ("yes" or "no")))
                        {
                            Error(line, "A yes / no question expects yes or no: yes / no, expect yes.");
                            return false;
                        }
                        item.Expect.AddRange(lowered.Distinct());
                        break;
                    case ItemKind.OneOf:
                        foreach (var e in Choose(expect, item.Options))
                        {
                            var option = item.Options.FirstOrDefault(o => o.Equals(e, StringComparison.OrdinalIgnoreCase));
                            if (option is null)
                            {
                                Error(line, $"\"{e}\" is no option of this question ({string.Join(" / ", item.Options)}).");
                                return false;
                            }
                            if (!item.Expect.Contains(option, StringComparer.Ordinal))
                                item.Expect.Add(option);
                        }
                        break;
                    default:
                        Error(line, "Only a yes / no or a choice of one expects an answer; a number or a count takes a range: number 2..8.");
                        return false;
                }
            }
            return true;
        }

        // at least Mileage, at most Mileage + 5000, same as known Licence plate: how the answer compares with what is known (W-53)
        private bool Known(ItemBuilder item, Match part, int line)
        {
            var field = part.Groups["field"].Value.Trim();
            var relation = part.Groups["how"].Value.ToLowerInvariant() switch { "least" => KnownRelation.AtLeast, "most" => KnownRelation.AtMost, _ => KnownRelation.Same };
            if (field.Length == 0)
            {
                Error(line, "Say which field of the asset the answer is compared with: at least Mileage, same as known Licence plate.");
                return false;
            }
            if (Plain().IsMatch(field))
            {
                Error(line, $"{part.Value.Trim()} names no field of the asset; numbers are a range: number 2..8, number 2.., number ..8.");
                return false;
            }
            if (item.Compare.Any(r => r.Relation == relation || r.Relation == KnownRelation.Same || relation == KnownRelation.Same))
            {
                Error(line, "An answer is compared with one field at each end: at least Mileage, at most Mileage + 5000; or same as known Mileage alone.");
                return false;
            }
            var by = part.Groups["by"].Success ? Number(part.Groups["by"].Value) : 0;
            item.Compare.Add(new KnownRule(relation, field, part.Groups["sign"].Value == "-" ? -by : by));
            return true;
        }

        // whether the question can be compared as written, and says each end once
        private bool Compares(ItemBuilder item, string? expect, int line)
        {
            var same = item.Compare[0].Relation == KnownRelation.Same;
            if (!same && item.Kind is not (ItemKind.Number or ItemKind.Count or ItemKind.Date))
                Error(line, "Only a number, a count or a date is at least or at most what is known; anything else is the same: same as known Licence plate.");
            else if (item.Kind is ItemKind.Check or ItemKind.ManyOf or ItemKind.Photo or ItemKind.Damages)
                Error(line, "A tick, photos and many of aren't compared with what is known: same as known goes with yes / no, a number, a count, a text, a scan, a date or one of some choices.");
            else if (item.Kind != ItemKind.Number && item.Compare.Any(r => r.By % 1 != 0))
                Error(line, "A count and days are whole numbers: date, at least Next inspection + 30.");
            else if (same && (expect is not null || item.Format is not null || item.List is { Expected: true }))
                Error(line, "same as known says which answer is expected already: leave out the other one.");
            else if (item.Kind is ItemKind.Number or ItemKind.Count or ItemKind.Date
                && ((item.Compare.Any(r => r.Relation != KnownRelation.AtMost) && (item.Min is not null || item.From is not null))
                    || (item.Compare.Any(r => r.Relation != KnownRelation.AtLeast) && (item.Max is not null || item.To is not null))))
                Error(line, "The range and what is known say the same end twice: number km ..900000, at least Mileage.");
            else
                return true;
            return false;
        }

        // the parts of a spec: separated by commas outside double quotes and brackets (a pattern, a separator or what a
        // pattern means may hold a comma)
        private static List<string> Parts(string spec)
        {
            var parts = new List<string>();
            var start = 0;
            var quoted = false;
            var depth = 0;
            for (var i = 0; i <= spec.Length; i++)
            {
                if (i < spec.Length && spec[i] == '"')
                    quoted = !quoted;
                else if (i < spec.Length && !quoted && spec[i] == '(')
                    depth++;
                else if (i < spec.Length && !quoted && spec[i] == ')' && depth > 0)
                    depth--;
                if (i == spec.Length || (spec[i] == ',' && !quoted && depth == 0))
                {
                    var part = spec[start..i].Trim();
                    if (part.Length > 0)
                        parts.Add(part);
                    start = i + 1;
                }
            }
            return parts;
        }

        // like "AA-9999" / "AAA-999", expect like …, pattern "LS-\d{5}" (LS- and five digits), expect pattern …
        private Format? FormatOf(Match part, int line)
        {
            var expected = part.Groups["expect"].Success;
            var rest = part.Groups["rest"].Value.Trim();
            if (part.Groups["how"].Value.Equals("like", StringComparison.OrdinalIgnoreCase))
            {
                var masks = new List<string>();
                foreach (var written in Slash().Split(rest).Select(m => m.Trim()))
                {
                    if (written.Length < 3 || written[0] != '"' || written[^1] != '"' || written[1..^1].Contains('"', StringComparison.Ordinal))
                    {
                        Error(line, "Masks are in double quotes, separated by /: like \"AA-9999\" / \"AAA-999\" (A a letter, 9 a digit, # either, * anything).");
                        return null;
                    }
                    masks.Add(written[1..^1]);
                }
                return new Format(FormatKind.Like, masks, TextChecks.MaskPattern(masks), null, expected);
            }
            var pattern = PatternText().Match(rest);
            if (!pattern.Success)
            {
                Error(line, "A pattern is in double quotes, what it means in brackets after it: pattern \"LS-\\d{5}\" (LS- and five digits).");
                return null;
            }
            var text = pattern.Groups["pattern"].Value;
            if (TextChecks.PatternMistake(text) is { } mistake)
            {
                Error(line, mistake);
                return null;
            }
            var description = pattern.Groups["description"].Success ? pattern.Groups["description"].Value.Trim().Trim('"').Trim() : null;
            return new Format(FormatKind.Pattern, [text], text, string.IsNullOrEmpty(description) ? null : description, expected);
        }

        // split by ";" into SSCC / - / Best before / ..., split GS1 into SSCC (00) / Batch (10): the questions are found once
        // the whole checklist is read (Splits)
        private bool SplitSpec(ItemBuilder item, string part, int line)
        {
            var match = SplitBy().Match(part);
            if (!match.Success)
            {
                Error(line, "Say how the code holds its values and which questions they fill: split by \";\" into SSCC / Batch, or split GS1 into SSCC (00) / Batch (10) (also DI, JSON, URL, by \";\" and \"=\", by positions).");
                return false;
            }
            SplitFormat format;
            string? separator = null, pair = null;
            if (match.Groups["positions"].Success)
                format = SplitFormat.Positions;
            else if (match.Groups["format"].Success)
                format = match.Groups["format"].Value.ToLowerInvariant() switch
                {
                    "gs1" => SplitFormat.Gs1,
                    "json" => SplitFormat.Json,
                    "url" => SplitFormat.Url,
                    _ => SplitFormat.DataIdentifiers,
                };
            else
            {
                separator = Separator(match.Groups["sep"].Value, line);
                if (separator is null)
                    return false;
                if (match.Groups["pair"].Success)
                {
                    pair = Separator(match.Groups["pair"].Value, line);
                    if (pair is null)
                        return false;
                    if (pair == separator)
                    {
                        Error(line, "A name and its value are joined by something else than what separates the pairs: split by \";\" and \"=\".");
                        return false;
                    }
                }
                format = pair is null ? SplitFormat.Separated : SplitFormat.Pairs;
            }
            var names = Slash().Split(match.Groups["into"].Value).Select(n => n.Trim()).ToList();
            var rest = format == SplitFormat.Separated && names.Count > 1 && names[^1] is "..." or "…";
            if (rest)
                names.RemoveAt(names.Count - 1);
            if (names.Any(n => n.Length == 0) || names.All(n => n == "-") || (format == SplitFormat.Separated && names.Count < 2 && !rest))
            {
                Error(line, "Name the questions it fills with / between them: into SSCC / Batch (- leaves a part out, ... the parts after the last).");
                return false;
            }
            var parts = new List<(string Name, string? Tag)>();
            foreach (var name in names)
            {
                if (format == SplitFormat.Separated)
                {
                    parts.Add((name, null));
                    continue;
                }
                if (name == "-")
                {
                    Error(line, "Leave a value out by not naming it; - and ... only skip parts of a split by a separator.");
                    return false;
                }
                var tagged = Tagged().Match(name);
                if (!tagged.Success)
                {
                    Error(line, $"Say where \"{name}\"'s value is in the code, in parentheses: {Example(format)}.");
                    return false;
                }
                var tag = Tag(format, tagged.Groups["tag"].Value.Trim(), line);
                if (tag is null)
                    return false;
                parts.Add((tagged.Groups["name"].Value.Trim(), tag));
            }
            item.Split = new PendingSplit(format, parts, separator, pair, rest);
            return true;
        }

        private static string Example(SplitFormat format) => format switch
        {
            SplitFormat.Gs1 => "SSCC (00) / Batch (10) / Best before (15)",
            SplitFormat.DataIdentifiers => "Part number (P) / Batch (1T) / Quantity (Q)",
            SplitFormat.Positions => "SSCC (1-18) / Batch (19-28) / Rest (29-)",
            SplitFormat.Json => "SSCC (sscc) / Batch (lot.number)",
            SplitFormat.Url => "Batch (lot) / Best before (exp)",
            _ => "SSCC (NVE) / Batch (CH)",
        };

        // ";" / ';' / semicolon: null after an error
        private string? Separator(string written, int line)
        {
            if (written.Length >= 2 && written[0] is '"' or '\'')
                return written[1..^1];
            var word = Separators.FirstOrDefault(s => s.Word.Equals(written, StringComparison.OrdinalIgnoreCase));
            if (word.Word is null)
                Error(line, $"\"{written}\" is no separator: write it in quotes (\";\") or as {string.Join(", ", Separators.Select(s => s.Word))}.");
            return word.Separator;
        }

        // a tag as the format reads it: null after an error
        private string? Tag(SplitFormat format, string tag, int line)
        {
            switch (format)
            {
                case SplitFormat.Gs1:
                    if (Gs1.Find(tag) is { } ai)
                        return ai.Ai.EndsWith('n') ? ai.Ai : tag;
                    Error(line, $"\"{tag}\" is no GS1 application identifier this checklist reads: 00 (SSCC), 01 (GTIN), 10 (batch), 15 (best before), 17 (expiry), 21 (serial), 37 (count), 310n (net weight in kg) and others.");
                    return null;
                case SplitFormat.DataIdentifiers:
                    if (Identifier().IsMatch(tag.ToUpperInvariant()))
                        return tag.ToUpperInvariant();
                    Error(line, $"\"{tag}\" is no data identifier: up to three digits and a letter, such as P, 1T, Q, S, 16D.");
                    return null;
                case SplitFormat.Positions:
                    var range = Positions().Match(tag.Replace(" ", "", StringComparison.Ordinal));
                    if (range.Success && (!range.Groups["to"].Success || int.Parse(range.Groups["to"].Value, CultureInfo.InvariantCulture) >= int.Parse(range.Groups["from"].Value, CultureInfo.InvariantCulture)))
                        return range.Value;
                    Error(line, $"\"{tag}\" are no positions: the first and last character, counted from 1 (19-28), or from one to the end (29-).");
                    return null;
                default:
                    if (tag.Contains(' ', StringComparison.Ordinal))
                    {
                        Error(line, $"\"{tag}\" is no name of a value: write it without spaces, as it is in the code.");
                        return null;
                    }
                    return tag;
            }
        }

        // the questions each split fills: named by text or key, anywhere in the checklist, in the scan's own repeats
        private void Splits()
        {
            foreach (var scan in questions.Where(q => q.Split is not null))
            {
                var pending = scan.Split!;
                var into = new List<SplitPart>();
                foreach (var (name, tag) in pending.Into)
                {
                    if (name == "-")
                    {
                        into.Add(new SplitPart(null));
                        continue;
                    }
                    var byLabel = questions.Where(q => q.Label.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                    var matches = byLabel.Count > 0 ? byLabel : questions.Where(q => q.Key == name).ToList();
                    if (matches.Count != 1)
                    {
                        Error(scan.Line, matches.Count == 0
                            ? $"No question reads \"{name}\": write its text as it is written (or its key)."
                            : $"Several questions read \"{name}\": name one by its key ({string.Join(", ", matches.Select(m => m.Key))}).");
                        return;
                    }
                    var target = matches[0];
                    if (ReferenceEquals(target, scan) || into.Any(p => p.Key == target.Key))
                    {
                        Error(scan.Line, $"\"{target.Label}\" is filled twice by this split, or by itself.");
                        return;
                    }
                    if (target.Kind is not (ItemKind.Text or ItemKind.Scan or ItemKind.Number or ItemKind.Count or ItemKind.Date or ItemKind.YesNo or ItemKind.OneOf))
                    {
                        Error(scan.Line, $"\"{target.Label}\" can't be filled from a code: a split fills text, scan, number, count, date, yes / no and a choice of one.");
                        return;
                    }
                    if (pending.Format == SplitFormat.Gs1 && Gs1.Find(tag!) is { } ai && !Fills(ai.Kind, target.Kind))
                    {
                        Error(scan.Line, $"GS1 ({tag}) holds {(ai.Kind == Gs1Kind.Date ? "a date" : ai.Kind == Gs1Kind.Text ? "no date" : "a number")}, so it can't fill \"{target.Label}\" ({target.Kind.ToString().ToLowerInvariant()}).");
                        return;
                    }
                    if (target.Scope.Count != scan.Scope.Count || target.Scope.Where((r, i) => !ReferenceEquals(r, scan.Scope[i])).Any())
                    {
                        Error(scan.Line, $"\"{target.Label}\" is not asked in the same For each as this scan, so its value has no place there.");
                        return;
                    }
                    into.Add(new SplitPart(target.Key, tag));
                }
                scan.Built = new Split(pending.Format, into, pending.Separator, pending.Pair, pending.Rest);
            }
        }

        // same as SSCC: the question is found once the whole checklist is read, in the same For each or outside it
        private void SameAs()
        {
            foreach (var question in questions.Where(q => q.SameAsName is not null))
            {
                var name = question.SameAsName!;
                var byLabel = questions.Where(q => q.Label.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                var matches = byLabel.Count > 0 ? byLabel : questions.Where(q => q.Key == name).ToList();
                if (matches.Count != 1)
                {
                    Error(question.Line, matches.Count == 0
                        ? $"No question reads \"{name}\": write its text as it is written (or its key)."
                        : $"Several questions read \"{name}\": name one by its key ({string.Join(", ", matches.Select(m => m.Key))}).");
                    return;
                }
                var target = matches[0];
                if (ReferenceEquals(target, question))
                {
                    Error(question.Line, "A question is not the same as itself.");
                    return;
                }
                if (target.Kind is not (ItemKind.Text or ItemKind.Scan or ItemKind.Number or ItemKind.Count or ItemKind.Date))
                {
                    Error(question.Line, $"\"{target.Label}\" has no answer to compare: same as takes a text, a scan, a number, a count or a date.");
                    return;
                }
                if (target.Scope.Count > question.Scope.Count || target.Scope.Where((r, i) => !ReferenceEquals(r, question.Scope[i])).Any())
                {
                    Error(question.Line, $"\"{target.Label}\" is asked in another For each, so it has no answer next to this one.");
                    return;
                }
                question.SameAs = target.Key;
            }
        }

        // Damage: damages: the known ones and new ones, once in a checklist about an asset
        private void Damages()
        {
            foreach (var line in damages)
            {
                if (asset is null)
                    Error(line.Line, "Say whose damages, on a line of its own: Asset is Trailer.");
                else if (line.Scope.Count > 0)
                    Error(line.Line, "The damages are asked once, not in a For each: every known damage has its own question already.");
                else if (!ReferenceEquals(line, damages[0]))
                    Error(line.Line, $"The damages are asked already, on line {damages[0].Line}.");
                else if (line.Children.Count > 0)
                    Error(line.Children[0].Line, "Nothing depends on the damages: they have no answer of their own.");
            }
        }

        // updates Mileage: once per field and asked once, so there is one answer to take over. Whether the type has the field is known
        // when a run starts
        private void Updates()
        {
            if (asset is null)
            {
                foreach (var question in questions.Where(q => q.Compare.Count > 0))
                    Error(question.Line, $"Say whose {question.Compare[0].Field} is known, on a line of its own: Asset is Trailer.");
            }
            var fields = new Dictionary<string, ItemBuilder>(StringComparer.Ordinal);
            foreach (var question in questions.Where(q => q.Updates is not null))
            {
                if (asset is null)
                    Error(question.Line, $"Say what the checklist is about, on a line of its own, so that \"{question.Label}\" can update it: Asset is Trailer.");
                else if (question.Scope.Count > 0)
                    Error(question.Line, $"\"{question.Label}\" is asked once for each {question.Scope[^1].Label}, so it has no single answer to update {question.Updates} with.");
                else if (!fields.TryAdd(KeyOf(question.Updates!), question))
                    Error(question.Line, $"{question.Updates} is updated by \"{fields[KeyOf(question.Updates!)].Label}\" already, on line {fields[KeyOf(question.Updates!)].Line}.");
            }
        }

        // what a GS1 AI's data may answer: a date only a date (or a text), a measure a number, a count a count or a number
        private static bool Fills(Gs1Kind ai, ItemKind question) => question is ItemKind.Text or ItemKind.Scan || ai switch
        {
            Gs1Kind.Date => question == ItemKind.Date,
            Gs1Kind.Decimal => question == ItemKind.Number,
            Gs1Kind.Count => question is ItemKind.Count or ItemKind.Number,
            _ => question is ItemKind.YesNo or ItemKind.OneOf or ItemKind.Number or ItemKind.Count,
        };

        private bool Kind(ItemBuilder item, string part, int line)
        {
            var lower = part.ToLowerInvariant();
            var words = part.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            switch (words[0].ToLowerInvariant())
            {
                case "check" or "tick" when words.Length == 1:
                    item.Kind = ItemKind.Check;
                    return true;
                case "text" when words.Length == 1:
                    item.Kind = ItemKind.Text;
                    return true;
                case "text" when words.Length == 2:
                    item.Kind = ItemKind.Text;
                    return Length(item, words[1], line);
                case "date" when words.Length == 1:
                    item.Kind = ItemKind.Date;
                    return true;
                case "date" when words.Length == 2:
                    item.Kind = ItemKind.Date;
                    return Days(item, words[1], line);
                case "damages" when words.Length == 1:
                    item.Kind = ItemKind.Damages;
                    return true;
                case "damages":
                    Error(line, "damages takes nothing more: Damage on the trailer: damages.");
                    return false;
                case "photo" or "photos":
                    item.Kind = ItemKind.Photo;
                    return UnitAndRange(item, words.Skip(1).ToList(), line);
                case "scan":
                    item.Kind = ItemKind.Scan;
                    return Formats(item, part[words[0].Length..].Trim(), line);
                case "number":
                case "count":
                    item.Kind = words[0].Equals("count", StringComparison.OrdinalIgnoreCase) ? ItemKind.Count : ItemKind.Number;
                    return UnitAndRange(item, words.Skip(1).ToList(), line);
                case "text":
                    Error(line, "A text takes its length, in characters: text 6..10, text 18.");
                    return false;
                case "date":
                    Error(line, "A date takes the days it is expected in: date today+14.., date ..today, date 2026-01-01..2026-12-31.");
                    return false;
                case "check" or "tick":
                    Error(line, $"{words[0]} takes nothing more; a unit and a range belong to a number: number °C 2..8.");
                    return false;
            }
            if (Slash().Replace(lower, "/") == "yes/no")
            {
                item.Kind = ItemKind.YesNo;
                return true;
            }
            string? list = null;
            foreach (var (prefix, kind) in Choices)
            {
                if (lower.StartsWith(prefix, StringComparison.Ordinal))
                {
                    item.Kind = kind;
                    list = part[prefix.Length..].TrimStart(':', ' ');
                    break;
                }
            }
            if (list is null && part.Contains('/', StringComparison.Ordinal))
            {
                item.Kind = ItemKind.OneOf;
                list = part;
            }
            if (list is null)
            {
                Error(line, $"\"{part}\" is no kind of answer. Use check, yes / no, number, count, text, scan, photo, date, damages, a / b / c (one of them) or many of a / b / c.");
                return false;
            }
            var options = Slash().Split(list).Select(o => o.Trim()).Where(o => o.Length > 0).ToArray();
            if (options.Length < 2)
            {
                Error(line, "A choice has at least two options, separated by /: ok / damaged / rejected.");
                return false;
            }
            var twice = options.GroupBy(o => o, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (twice is not null)
            {
                Error(line, $"The option \"{twice.Key}\" is there twice.");
                return false;
            }
            var keyless = options.FirstOrDefault(o => KeyOf(o).Length == 0);
            if (keyless is not null)
            {
                Error(line, $"The option \"{keyless}\" needs a letter or a digit.");
                return false;
            }
            item.Options.AddRange(options);
            return true;
        }

        // a run's day to check relative bounds against, far from the ends of the calendar
        private static readonly DateOnly Sample = new(2000, 1, 1);

        // date today+14.., date ..today, date today-1..today, date 2026-01-01..: the days a date is expected in
        private bool Days(ItemBuilder item, string word, int line)
        {
            var range = DayRange().Match(word);
            if (!range.Success || word == ".."
                || (range.Groups["from"].Success && !ChecklistAnswers.DayBound(range.Groups["from"].Value, Sample).HasValue)
                || (range.Groups["to"].Success && !ChecklistAnswers.DayBound(range.Groups["to"].Value, Sample).HasValue))
            {
                Error(line, $"\"{word}\" is no range of days: today, today+14, today-1 or a day as 2026-12-31, as from..to, from.. or ..to.");
                return false;
            }
            item.From = range.Groups["from"].Success ? range.Groups["from"].Value.ToLowerInvariant() : null;
            item.To = range.Groups["to"].Success ? range.Groups["to"].Value.ToLowerInvariant() : null;
            // both relative or both days: comparable without the run's day
            if (item.From is { } from && item.To is { } to && from.StartsWith('t') == to.StartsWith('t')
                && ChecklistAnswers.DayBound(from, Sample) > ChecklistAnswers.DayBound(to, Sample))
            {
                Error(line, $"The range starts above its end: {word}.");
                return false;
            }
            return true;
        }

        // text 6..10, text 18: how many characters, in whole numbers
        private bool Length(ItemBuilder item, string word, int line)
        {
            if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var exactly) && exactly > 0)
            {
                (item.Min, item.Max) = (exactly, exactly);
                return true;
            }
            var range = Range().Match(word);
            if (!range.Success || word == ".."
                || (range.Groups[1].Success && !int.TryParse(range.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                || (range.Groups[2].Success && !int.TryParse(range.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                Error(line, $"\"{word}\" is no length: a text takes whole numbers of characters, text 6..10, text 18 or text ..35.");
                return false;
            }
            item.Min = range.Groups[1].Success ? Number(range.Groups[1].Value) : null;
            item.Max = range.Groups[2].Success ? Number(range.Groups[2].Value) : null;
            if (item.Min > item.Max)
            {
                Error(line, $"The range starts above its end: {word}.");
                return false;
            }
            return true;
        }

        // scan QR code / Code 128: the formats the camera looks for; none: any
        private bool Formats(ItemBuilder item, string list, int line)
        {
            foreach (var written in Slash().Split(list).Select(f => f.Trim()).Where(f => f.Length > 0))
            {
                var format = ScanFormats.Parse(written);
                if (format is null)
                {
                    Error(line, $"\"{written}\" is no barcode format. Leave it out for any, or name some: scan QR code / Code 128 ({string.Join(", ", ScanFormats.Names)}).");
                    return false;
                }
                if (!item.Options.Contains(format, StringComparer.Ordinal))
                    item.Options.Add(format);
            }
            return true;
        }

        private static readonly (string Prefix, ItemKind Kind)[] Choices =
        [
            ("many of ", ItemKind.ManyOf), ("many of:", ItemKind.ManyOf), ("one or more of ", ItemKind.ManyOf),
            ("one of ", ItemKind.OneOf), ("one of:", ItemKind.OneOf),
        ];

        // number °C 2..8 / count 1.. : a unit (any words that are no range) and at most one range
        private bool UnitAndRange(ItemBuilder item, List<string> words, int line)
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
                        Error(line, $"\"{word}\" is no range: write numbers with a decimal point, from..to, from.. or ..to: number °C 2..8.");
                        return false;
                    }
                    unit.Add(word);
                    continue;
                }
                if (ranged)
                {
                    Error(line, "A question has one range: number °C 2..8.");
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
                    Error(line, "A count's range is whole numbers from 0: count 1..24.");
                    return false;
                }
                if (item.Kind == ItemKind.Photo && ((item.Min is { } fewest && (fewest < 1 || fewest % 1 != 0))
                    || (item.Max is { } most && (most < 1 || most % 1 != 0 || most > ChecklistAnswers.MaxPhotos))))
                {
                    Error(line, $"A photo question takes 1 to {ChecklistAnswers.MaxPhotos} photos, in whole numbers: photo 2..5; none at all is optional.");
                    return false;
                }
            }
            if (item.Kind == ItemKind.Photo && unit.Count > 0)
            {
                Error(line, $"\"{string.Join(' ', unit)}\" is not understood after photo: write how many, photo 2..5, or nothing.");
                return false;
            }
            if (item.Kind == ItemKind.Count && unit.Count > 0)
            {
                Error(line, $"A count has no unit (\"{string.Join(' ', unit)}\"); say what is counted in the text: Pallets: count.");
                return false;
            }
            item.Unit = unit.Count > 0 ? string.Join(' ', unit) : null;
            return true;
        }
    }

    // an open line: a question, an If (below a question, or a group or sections), or a For each
    private sealed class Node(int indent, int line)
    {
        public int Indent { get; } = indent;
        public int Line { get; } = line;
        public ItemBuilder? Question { get; init; }
        public Condition? Condition { get; init; }
        public ItemBuilder? Owner { get; set; }
        public ItemBuilder? Group { get; set; }
        public ItemBuilder? Repeat { get; init; }
        public string Label { get; init; } = "";
        public Node? Above { get; init; }
        public bool Sections { get; set; }
        public bool Filled { get; set; }
        public ItemBuilder? Last { get; set; }
        public IReadOnlyList<ItemBuilder> Scope { get; init; } = [];
    }

    private sealed class SectionBuilder(string title, Condition? when)
    {
        public string Title { get; } = title;
        public string? Text { get; set; }
        public List<ItemBuilder> Items { get; } = [];
        public Condition? When { get; } = when;
        public ItemBuilder? Last { get; set; }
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
        public Repeat? Repeat { get; init; }
        public List<ItemBuilder> Children { get; } = [];
        public IReadOnlyList<ItemBuilder> Scope { get; set; } = [];
        public int Line { get; } = line;
        public PendingSplit? Split { get; set; }
        public bool Unique { get; set; }
        public bool AcrossRuns { get; set; }
        public ValueList? List { get; set; }
        public Format? Format { get; set; }
        public string? Check { get; set; }
        public bool Digits { get; set; }
        public bool Capitals { get; set; }
        public string? From { get; set; }
        public string? To { get; set; }
        public string? SameAsName { get; set; }
        public string? SameAs { get; set; }
        public Split? Built { get; set; }
        public string? Updates { get; set; }
        public List<KnownRule> Compare { get; } = [];

        public Item Build() => new(Key!, Label, Kind, Unit, Min, Max, Options, Expect, Optional, Hint, When,
            Children.Select(c => c.Build()).ToList(), Line, Repeat, Built, Unique, Format, Check, Digits, Capitals, From, To, SameAs, AcrossRuns, List, Updates,
            Compare: Compare.Count > 0 ? Compare : null);
    }
}

// a split as written, before its questions are found
internal sealed record PendingSplit(SplitFormat Format, IReadOnlyList<(string Name, string? Tag)> Into, string? Separator, string? Pair, bool Rest);
