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
/// <param name="Converted">
/// For a text in the first format (<c>- Item {kind}</c>): the same checklist in today's format, which the editor offers to
/// take over; <see langword="null"/> otherwise.
/// </param>
public sealed record ParseResult(ChecklistDefinition? Definition, IReadOnlyList<Diagnostic> Diagnostics, int ItemCount, string? Converted = null);

/// <summary>
/// Reads the checklist language (docs/checklist-language.md, the description in <c>language.md</c>): one question per line,
/// <c>Question: kind</c>; <c># headings</c> start sections; <c>&gt; lines</c> are notes; indented below a question,
/// <c>If no:</c> shows questions for its answers; <c>If Seal intact is no:</c> looks at another question's answer, anywhere;
/// <c>For each pallet:</c> asks its questions once per pallet. Deterministic and without reflection. A text in the first format
/// is read by <see cref="ChecklistParserV1"/> and comes back with <see cref="ParseResult.Converted"/>.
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
    public static ParseResult Parse(string source)
    {
        if (ChecklistParserV1.IsFirstFormat(source))
        {
            var old = ChecklistParserV1.Parse(source);
            return old with { Converted = old.Definition is { } definition ? ChecklistPrinter.Print(definition) : null };
        }
        return new Reader(source).Read();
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
    private static partial Regex Range();

    [GeneratedRegex(@"^-?\d+(?:\.\d+)?$")]
    private static partial Regex Plain();

    [GeneratedRegex(@"^#[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex KeyPart();

    [GeneratedRegex(@"^split by\s+(?:""(?<quoted>[^""]+)""|'(?<single>[^']+)'|(?<word>semicolon|comma|tab|pipe))\s+into\s+(?<into>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SplitBy();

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

                if (parent is { Question: not null })
                {
                    Error(number, "A line indented below a question starts with If …: (questions for some answers) or > (a note).");
                    continue;
                }
                var item = Question(line, number);
                if (item is null)
                    continue;
                Place(parent, item);
                questions.Add(item);
                stack.Add(new Node(indent, number) { Question = item, Scope = item.Scope });
            }

            if (count == 0 && diagnostics.Count == 0)
                Error(1, "A checklist needs at least one question: Delivery note number: text.");
            Splits();
            foreach (var empty in sections.Where(s => s.Items.Count == 0 && s.Text is null && s.Title.Length > 0))
                Error(empty.Line, $"The section \"{empty.Title}\" has no question.");
            foreach (var block in blocks.Where(b => !b.Filled))
                Error(block.Line, block.Repeat is not null
                    ? "For each …: needs at least one question indented below it."
                    : "If …: needs at least one question indented below it.");

            var ordered = diagnostics.OrderBy(d => d.Line).ToList();
            var definition = ordered.Count == 0
                ? new ChecklistDefinition(sections.Select(s => new Section(s.Title, s.Text, s.Items.Select(b => b.Build()).ToList(), s.When)).ToList())
                : null;
            return new ParseResult(definition, ordered, count);
        }

        private void Error(int line, string message) => diagnostics.Add(new Diagnostic(line, message));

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
                    || (target.Kind is ItemKind.YesNo or ItemKind.OneOf && target.Expect.Count == 0)
                    || (target.Kind is ItemKind.Number or ItemKind.Count && target.Min is null && target.Max is null))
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

        // Question: kind, more … / a line without a colon: a tick
        private ItemBuilder? Question(string content, int line)
        {
            if (content.EndsWith(':'))
            {
                Error(line, "A line ending in a colon starts If …: or For each …:. For a question, say what is asked after the colon: Seal number: text.");
                return null;
            }
            var colon = content.LastIndexOf(':');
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
            var parts = spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var typed = false;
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
            if (!typed && parts.Length > 0)
                item.Kind = ItemKind.Check;
            if (item.SplitInto is not null && item.Kind != ItemKind.Scan)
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

        // split by ";" into SSCC / - / Best before: the questions are found once the whole checklist is read (Splits)
        private bool SplitSpec(ItemBuilder item, string part, int line)
        {
            var match = SplitBy().Match(part);
            if (!match.Success)
            {
                Error(line, "Say what separates the parts and which questions they fill: split by \";\" into SSCC / Batch / Best before (- leaves a part out; a comma is written split by comma).");
                return false;
            }
            var separator = match.Groups["word"].Success
                ? match.Groups["word"].Value.ToLowerInvariant() switch { "comma" => ",", "tab" => "\t", "pipe" => "|", _ => ";" }
                : match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["single"].Value;
            var into = Slash().Split(match.Groups["into"].Value).Select(n => n.Trim()).ToList();
            if (into.Count < 2 || into.Any(n => n.Length == 0) || into.All(n => n == "-"))
            {
                Error(line, "A split fills at least two parts, named with / between them: into SSCC / Batch (- leaves a part out).");
                return false;
            }
            item.SplitSeparator = separator;
            item.SplitInto = into;
            return true;
        }

        // the questions each split fills: named by text or key, anywhere in the checklist, in the scan's own repeats
        private void Splits()
        {
            foreach (var scan in questions.Where(q => q.SplitInto is not null))
            {
                var keys = new List<string?>();
                foreach (var name in scan.SplitInto!)
                {
                    if (name == "-")
                    {
                        keys.Add(null);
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
                    if (ReferenceEquals(target, scan) || keys.Contains(target.Key))
                    {
                        Error(scan.Line, $"\"{target.Label}\" is filled twice by this split, or by itself.");
                        return;
                    }
                    if (target.Kind is not (ItemKind.Text or ItemKind.Scan or ItemKind.Number or ItemKind.Count or ItemKind.Date or ItemKind.YesNo or ItemKind.OneOf))
                    {
                        Error(scan.Line, $"\"{target.Label}\" can't be filled from a code: a split fills text, scan, number, count, date, yes / no and a choice of one.");
                        return;
                    }
                    if (target.Scope.Count != scan.Scope.Count || target.Scope.Where((r, i) => !ReferenceEquals(r, scan.Scope[i])).Any())
                    {
                        Error(scan.Line, $"\"{target.Label}\" is not asked in the same For each as this scan, so its part has no place there.");
                        return;
                    }
                    keys.Add(target.Key);
                }
                scan.Split = new Split(scan.SplitSeparator!, keys);
            }
        }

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
                case "date" when words.Length == 1:
                    item.Kind = ItemKind.Date;
                    return true;
                case "photo" or "photos":
                    item.Kind = ItemKind.Photo;
                    return Measure(item, words.Skip(1).ToList(), line);
                case "scan":
                    item.Kind = ItemKind.Scan;
                    return Formats(item, part[words[0].Length..].Trim(), line);
                case "number":
                case "count":
                    item.Kind = words[0].Equals("count", StringComparison.OrdinalIgnoreCase) ? ItemKind.Count : ItemKind.Number;
                    return Measure(item, words.Skip(1).ToList(), line);
                case "check" or "tick" or "text" or "date":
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
                Error(line, $"\"{part}\" is no kind of answer. Use check, yes / no, number, count, text, scan, photo, date, a / b / c (one of them) or many of a / b / c.");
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
        public string? SplitSeparator { get; set; }
        public List<string>? SplitInto { get; set; }
        public Split? Split { get; set; }

        public Item Build() => new(Key!, Label, Kind, Unit, Min, Max, Options, Expect, Optional, Hint, When,
            Children.Select(c => c.Build()).ToList(), Line, Repeat, Split);
    }
}
