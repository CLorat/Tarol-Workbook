using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Workbook.Hosting.Pdf;

/// <summary>The fonts a <see cref="PdfDocument"/> writes with: PDF standard fonts, never embedded.</summary>
public enum PdfFont
{
    /// <summary>Helvetica.</summary>
    Regular,

    /// <summary>Helvetica-Bold.</summary>
    Bold,

    /// <summary>Helvetica-Oblique.</summary>
    Italic,
}

/// <summary>
/// A small PDF writer (PDF 1.4): A4 pages of text, lines and grey boxes in the standard fonts with the WinAnsi encoding
/// (German umlauts, ß, €, °, dashes and quotes; any other character prints as ?). Content streams are compressed. No date or
/// random id is written, so the same pages give the same bytes. Coordinates are points from the page's top left.
/// </summary>
public sealed class PdfDocument
{
    /// <summary>The width of an A4 page in points.</summary>
    public const double PageWidth = 595.28;

    /// <summary>The height of an A4 page in points.</summary>
    public const double PageHeight = 841.89;

    private readonly List<StringBuilder> pages = [];
    private StringBuilder? page;

    /// <summary>How many pages there are.</summary>
    public int PageCount => pages.Count;

    /// <summary>Starts a new page; drawing goes to it.</summary>
    public void AddPage()
    {
        page = new StringBuilder();
        pages.Add(page);
    }

    /// <summary>Makes <paramref name="index"/> the page drawing goes to (for footers once the page count is known).</summary>
    /// <param name="index">The page, from 0.</param>
    public void SelectPage(int index) => page = pages[index];

    /// <summary>Writes one line of text with its baseline at <paramref name="y"/>.</summary>
    /// <param name="x">From the left.</param>
    /// <param name="y">The baseline, from the top.</param>
    /// <param name="font">The font.</param>
    /// <param name="size">The size in points.</param>
    /// <param name="text">The text; line breaks print as spaces.</param>
    /// <param name="grey">The grey level, 0 black to 1 white.</param>
    public void Text(double x, double y, PdfFont font, double size, string text, double grey = 0)
    {
        var current = Current();
        current.Append(CultureInfo.InvariantCulture, $"{N(grey)} g BT /{Name(font)} {N(size)} Tf {N(x)} {N(PageHeight - y)} Td (");
        foreach (var b in Encode(text.Replace('\n', ' ')))
        {
            switch (b)
            {
                case (byte)'(' or (byte)')' or (byte)'\\':
                    current.Append('\\').Append((char)b);
                    break;
                case < 32 or > 126:
                    current.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
                    break;
                default:
                    current.Append((char)b);
                    break;
            }
        }
        current.Append(") Tj ET\n");
    }

    /// <summary>Draws a line.</summary>
    /// <param name="x1">Start, from the left.</param>
    /// <param name="y1">Start, from the top.</param>
    /// <param name="x2">End, from the left.</param>
    /// <param name="y2">End, from the top.</param>
    /// <param name="width">The line width.</param>
    /// <param name="grey">The grey level, 0 black to 1 white.</param>
    public void Line(double x1, double y1, double x2, double y2, double width = 0.5, double grey = 0.7) =>
        Current().Append(CultureInfo.InvariantCulture,
            $"{N(grey)} G {N(width)} w {N(x1)} {N(PageHeight - y1)} m {N(x2)} {N(PageHeight - y2)} l S\n");

    /// <summary>Fills a box.</summary>
    /// <param name="x">Left.</param>
    /// <param name="y">Top.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="grey">The grey level, 0 black to 1 white.</param>
    public void Box(double x, double y, double width, double height, double grey) =>
        Current().Append(CultureInfo.InvariantCulture,
            $"{N(grey)} g {N(x)} {N(PageHeight - y - height)} {N(width)} {N(height)} re f\n");

    /// <summary>How wide a text is in a font and size.</summary>
    /// <param name="font">The font.</param>
    /// <param name="size">The size.</param>
    /// <param name="text">The text.</param>
    /// <returns>The width in points.</returns>
    public static double Width(PdfFont font, double size, string text)
    {
        var widths = font == PdfFont.Bold ? FontMetrics.Bold : FontMetrics.Regular;
        var total = 0;
        foreach (var b in Encode(text))
            total += widths[b];
        return total * size / 1000;
    }

    /// <summary>Breaks a text into lines no wider than <paramref name="width"/>, at spaces (a word longer than a line is cut).</summary>
    /// <param name="font">The font.</param>
    /// <param name="size">The size.</param>
    /// <param name="text">The text; its line breaks are kept.</param>
    /// <param name="width">The widest line.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> Wrap(PdfFont font, double size, string text, double width)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : line + " " + word;
                if (Width(font, size, candidate) <= width)
                {
                    line = candidate;
                    continue;
                }
                if (line.Length > 0)
                    lines.Add(line);
                line = word;
                while (Width(font, size, line) > width && line.Length > 1)
                {
                    var cut = line.Length - 1;
                    while (cut > 1 && Width(font, size, line[..cut]) > width)
                        cut--;
                    lines.Add(line[..cut]);
                    line = line[cut..];
                }
            }
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>The document's bytes.</summary>
    /// <param name="title">The document's title (its properties).</param>
    /// <returns>The PDF.</returns>
    public byte[] ToBytes(string title)
    {
        if (pages.Count == 0)
            AddPage();
        using var output = new MemoryStream();
        var offsets = new List<long>();
        void Object(string body)
        {
            offsets.Add(output.Position);
            Write(output, $"{offsets.Count} 0 obj\n{body}\nendobj\n");
        }

        Write(output, "%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");
        // 1 catalog, 2 pages, 3-5 fonts, 6 info; then per page: its page object and its content
        const int first = 7;
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        var kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => $"{first + i * 2} 0 R"));
        Object($"<< /Type /Pages /Count {pages.Count} /Kids [{kids}] >>");
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");
        Object("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Oblique /Encoding /WinAnsiEncoding >>");
        Object($"<< /Title {Literal(title)} /Producer (Tarol Workbook) >>");
        for (var i = 0; i < pages.Count; i++)
        {
            Object($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(PageWidth)} {N(PageHeight)}] " +
                   $"/Resources << /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R >> >> /Contents {first + i * 2 + 1} 0 R >>");
            var content = Compress(Encoding.ASCII.GetBytes(pages[i].ToString()));
            offsets.Add(output.Position);
            Write(output, $"{offsets.Count} 0 obj\n<< /Length {content.Length} /Filter /FlateDecode >>\nstream\n");
            output.Write(content);
            Write(output, "\nendstream\nendobj\n");
        }
        var xref = output.Position;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            table.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info 6 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(output, table.ToString());
        return output.ToArray();
    }

    /// <summary>A text in Windows-1252: Latin-1 as it is, the typographic characters at 128-159, anything else as ?.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Encode(string text)
    {
        var bytes = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            bytes[i] = c switch
            {
                >= ' ' and <= '~' => (byte)c,
                >= '\u00a0' and <= '\u00ff' => (byte)c,
                '€' => 0x80, '‚' => 0x82, 'ƒ' => 0x83, '„' => 0x84, '…' => 0x85, '†' => 0x86, '‡' => 0x87, 'ˆ' => 0x88,
                '‰' => 0x89, 'Š' => 0x8a, '‹' => 0x8b, 'Œ' => 0x8c, 'Ž' => 0x8e, '‘' => 0x91, '’' => 0x92, '“' => 0x93,
                '”' => 0x94, '•' => 0x95, '–' => 0x96, '—' => 0x97, '˜' => 0x98, '™' => 0x99, 'š' => 0x9a, '›' => 0x9b,
                'œ' => 0x9c, 'ž' => 0x9e, 'Ÿ' => 0x9f,
                _ => (byte)'?',
            };
        }
        return bytes;
    }

    private StringBuilder Current() => page ?? throw new InvalidOperationException("Add a page first.");

    private static string Name(PdfFont font) => font switch
    {
        PdfFont.Bold => "F2",
        PdfFont.Italic => "F3",
        _ => "F1",
    };

    private static string N(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    // a text string in the document's properties, in UTF-16 (any character)
    private static string Literal(string text) =>
        "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    private static byte[] Compress(byte[] data)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return compressed.ToArray();
    }

    private static void Write(Stream stream, string text) => stream.Write(Encoding.Latin1.GetBytes(text));
}
