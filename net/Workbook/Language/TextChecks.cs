using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Workbook.Language;

/// <summary>
/// The checks of a text or a scan (decision W-23): its format (<c>like "AA-9999"</c>, <c>pattern "…"</c>), its length, a check
/// digit, digits only, capitals only. The phone mirrors them (<c>checklist.ts</c>); the server decides.
/// </summary>
public static class TextChecks
{
    /// <summary>The check digits a text or a scan can carry (<c>check GS1</c>).</summary>
    public static IReadOnlyList<(string Check, string Name)> CheckDigits { get; } =
        [("gs1", "GS1"), ("iso6346", "ISO 6346"), ("iban", "IBAN")];

    /// <summary>A format's regular expression for its masks: <c>A</c> a letter, <c>9</c> a digit, <c>#</c> either, <c>*</c> anything,
    /// a space one or more spaces, <c>\</c> before a character that character; the rest as written.</summary>
    /// <param name="masks">The masks.</param>
    /// <returns>The whole-text pattern, without anchors, in the syntax .NET and JavaScript (with the u flag) read alike.</returns>
    public static string MaskPattern(IReadOnlyList<string> masks)
    {
        ArgumentNullException.ThrowIfNull(masks);
        return string.Join('|', masks.Select(mask =>
        {
            var text = new StringBuilder();
            for (var i = 0; i < mask.Length; i++)
            {
                var c = mask[i];
                if (c == '\\' && i + 1 < mask.Length)
                {
                    text.Append(Literal(mask[++i]));
                    continue;
                }
                text.Append(c switch
                {
                    'A' => @"\p{L}",
                    '9' => "[0-9]",
                    '#' => @"[\p{L}0-9]",
                    '*' => ".*",
                    ' ' => " +",
                    _ => Literal(c),
                });
            }
            return text.ToString();
        }));
    }

    /// <summary>A format's regular expression for one text as it is.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The pattern, as <see cref="MaskPattern"/> gives it.</returns>
    public static string ExactPattern(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Concat(text.Trim().Select(Literal));
    }

    // a literal: only the characters that are syntax are escaped, as JavaScript's u flag allows no other escape
    private static string Literal(char c) => @"^$\.*+?()[]{}|/".Contains(c, StringComparison.Ordinal) ? "\\" + c : c.ToString();

    /// <summary>
    /// Why a written pattern can't be used, or <see langword="null"/>: it must compile in .NET's non-backtracking engine (no
    /// lookaround, no backreference: a pattern can't hang the server) and use only what JavaScript reads the same.
    /// </summary>
    /// <param name="pattern">The pattern as written.</param>
    /// <returns>The mistake, or <see langword="null"/>.</returns>
    public static string? PatternMistake(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.Length == 0)
            return "A pattern needs a text: pattern \"LS-\\d{5}\".";
        if (Regex.IsMatch(pattern, @"(?<!\\)\(\?(?!:)"))
            return "Of the groups that start with (?, a pattern takes only (?:…): no lookaround, no named group, no option.";
        if (Regex.IsMatch(pattern, @"\\(?![dDwWsSbBtnr^$\\.*+?()\[\]{}|/]|p\{|P\{|u[0-9a-fA-F]{4})"))
            return "A pattern escapes only special characters and \\d \\w \\s \\b \\p{…}: write the character itself.";
        try
        {
            _ = new Regex($"^(?:{pattern})$", RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return null;
        }
        catch (ArgumentException e)
        {
            return $"The pattern can't be read: {e.Message}";
        }
        catch (NotSupportedException)
        {
            return "The pattern uses something a checklist doesn't take (a backreference, lookaround or the like).";
        }
    }

    // a checklist has few patterns and the server checks every answer: each is compiled once
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> Compiled = new(StringComparer.Ordinal);

    // \d, \w and \s take more than ASCII here than in JavaScript: a pattern that says [0-9] decides alike on both sides
    private static Regex Compile(string pattern) => Compiled.GetOrAdd(pattern, p =>
        new($"^(?:{pattern})$", RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));

    /// <summary>Whether a text is in a format: the whole text without its surrounding spaces, case ignored.</summary>
    /// <param name="format">The format.</param>
    /// <param name="value">The text.</param>
    /// <returns>Whether it matches.</returns>
    public static bool Matches(Format format, string value)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(value);
        return Compile(format.Pattern).IsMatch(value.Trim());
    }

    /// <summary>Whether a text's check digit is right (spaces don't count).</summary>
    /// <param name="check">The check digit (<see cref="CheckDigits"/>).</param>
    /// <param name="value">The text.</param>
    /// <returns>Whether it is right.</returns>
    public static bool CheckDigitHolds(string check, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        return check switch
        {
            "gs1" => Gs1Holds(text),
            "iso6346" => ContainerHolds(text),
            "iban" => IbanHolds(text),
            _ => false,
        };
    }

    // GTIN-8, -12, -13, -14, GSIN (17), SSCC (18): weights 3 and 1 from the right, the last digit makes it a multiple of 10
    private static bool Gs1Holds(string text)
    {
        if (text.Length is not (8 or 12 or 13 or 14 or 17 or 18) || !text.All(char.IsAsciiDigit))
            return false;
        var sum = 0;
        for (var i = text.Length - 2; i >= 0; i--)
            sum += (text[i] - '0') * ((text.Length - 2 - i) % 2 == 0 ? 3 : 1);
        return (10 - (sum % 10)) % 10 == text[^1] - '0';
    }

    // a container number: owner (3 letters), U/J/Z, 6 digits, the check digit (letters count 10.. without multiples of 11)
    private static bool ContainerHolds(string text)
    {
        if (text.Length != 11 || !text[..3].All(char.IsAsciiLetterUpper) || text[3] is not ('U' or 'J' or 'Z') || !text[4..].All(char.IsAsciiDigit))
            return false;
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            var c = text[i];
            int value;
            if (char.IsAsciiDigit(c))
                value = c - '0';
            else
            {
                value = 10 + (c - 'A');
                value += value > 10 ? (value - 1) / 10 : 0;   // 11, 22, 33 are left out
            }
            sum += value << i;
        }
        return sum % 11 % 10 == text[10] - '0';
    }

    // an IBAN: the first four characters to the end, letters as 10..35, the number modulo 97 is 1
    private static bool IbanHolds(string text)
    {
        if (text.Length is < 15 or > 34 || !text[..2].All(char.IsAsciiLetterUpper) || !text[2..4].All(char.IsAsciiDigit) || !text.All(char.IsAsciiLetterOrDigit))
            return false;
        var rest = 0;
        foreach (var c in text[4..] + text[..4])
        {
            var digits = char.IsAsciiDigit(c) ? (c - '0').ToString(CultureInfo.InvariantCulture) : (c - 'A' + 10).ToString(CultureInfo.InvariantCulture);
            foreach (var d in digits)
                rest = ((rest * 10) + (d - '0')) % 97;
        }
        return rest == 1;
    }

    /// <summary>
    /// What a text or a scan doesn't meet of the checks that refuse an answer (its length, digits, capitals, check digit, a
    /// format that isn't only expected): none when it fits.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="value">The answer.</param>
    /// <returns>The checks it doesn't meet: <c>length</c>, <c>digits</c>, <c>capitals</c>, <c>check</c>, <c>format</c>.</returns>
    public static IReadOnlyList<string> Problems(Item item, string value)
        => ProblemsOf(item, value);

    /// <summary>Whether the answer is one of the list's values (case and surrounding spaces ignored); any is while the values
    /// aren't copied in (a checklist, not a run).</summary>
    /// <param name="list">The list.</param>
    /// <param name="value">The answer.</param>
    /// <returns>Whether it is one of them.</returns>
    public static bool InList(ValueList list, string value)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(value);
        return list.Values is not { } values || values.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<string> ProblemsOf(Item item, string value)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(value);
        var problems = new List<string>();
        var text = value.Trim();
        var length = new StringInfo(text).LengthInTextElements;
        if ((item.Min is { } fewest && length < fewest) || (item.Max is { } most && length > most))
            problems.Add("length");
        if (item.Digits && !text.All(char.IsAsciiDigit))
            problems.Add("digits");
        if (item.Capitals && text.Any(char.IsLower))
            problems.Add("capitals");
        if (item.Check is { } check && !CheckDigitHolds(check, text))
            problems.Add("check");
        if (item.Format is { Expected: false } format && !Matches(format, text))
            problems.Add("format");
        if (item.List is { Expected: false } list && !InList(list, text))
            problems.Add("list");
        return problems;
    }
}
