using System.IO.Compression;
using Microsoft.Extensions.Configuration;
using Tarol.Options;
using System.Text;
using Workbook.Hosting;
using Workbook.Hosting.Pdf;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>The PDF of a filled-in checklist: a valid document, the items that showed with their answers, the same bytes twice.</summary>
public sealed class RunReportTests
{
    private static RunDetails Run(params (string Item, string Value, string? Note, bool Deviation)[] answers)
    {
        var definition = ChecklistParser.Parse("""
            # Arrival
            - Load space temperature {number °C 2..7}
            - Seal intact {yes/no, expect yes}
              - when no:
                - Seal number {text}
            - Remarks {text, optional}
            """).Definition!.ToJson();
        var at = new DateTimeOffset(2026, 12, 19, 9, 30, 0, TimeSpan.Zero);
        return new RunDetails(Guid.Empty, ChecklistTitle.Create("Inbound – Müller GmbH").GetValueOrThrow(),
            CustomerName.Create("Müller GmbH").GetValueOrThrow(), 3, Reference.Create("MÜ-88213").GetValueOrThrow(),
            PersonName.Create("Deniz Aydin").GetValueOrThrow(), "dev", at, at.AddMinutes(20), Option.None, answers.Length,
            answers.Count(a => a.Deviation), RunState.Completed,
            answers.Select(a => new Answer(ItemKey.Create(a.Item).GetValueOrThrow(), AnswerValue.Create(a.Value).GetValueOrThrow(),
                NoteOf(a.Note), a.Deviation, at, "dev")).ToList(), definition);
    }

    private static Option<Note> NoteOf(string? note) =>
        note is null ? Option.None : Option.Some(Note.Create(note).GetValueOrThrow());

    private static readonly TimeZoneInfo Berlin = RunPdf.Zone(new ConfigurationBuilder().Build());

    [Fact]
    public void WritesAValidPdfWithTheAnswersThatShowed()
    {
        var bytes = new RunReport { TimeZone = Berlin }.Write(Run(("load-space-temperature", "9.5", "Reefer off", true), ("seal-intact", "yes", null, false)));

        var text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
        AssertCrossReferences(text);
        var content = Contents(bytes);
        Assert.Contains("(9.5 \\260C) Tj", content, StringComparison.Ordinal);      // ° in WinAnsi
        Assert.Contains("(DEVIATION \\(expected 2 to 7 \\260C\\)) Tj", content, StringComparison.Ordinal);
        Assert.Contains("(Note: Reefer off) Tj", content, StringComparison.Ordinal);
        Assert.Contains("(M\\334-88213) Tj", content, StringComparison.Ordinal);         // Ü
        Assert.Contains("(2026-12-19 10:30) Tj", content, StringComparison.Ordinal);     // Berlin, an hour ahead of UTC
        Assert.DoesNotContain("Seal number", content, StringComparison.Ordinal);         // its condition (no) didn't hold
        Assert.Contains("(Remarks \\(optional\\)) Tj", content, StringComparison.Ordinal);
    }

    [Fact]
    public void AConditionsItemShowsForItsAnswer()
    {
        var content = Contents(new RunReport { TimeZone = Berlin }.Write(Run(("seal-intact", "no", "Seal missing", true), ("seal-number", "4711", null, false))));

        Assert.Contains("(Seal number) Tj", content, StringComparison.Ordinal);
        Assert.Contains("(4711) Tj", content, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameRunGivesTheSameBytes()
    {
        var run = Run(("seal-intact", "yes", null, false));

        Assert.Equal(new RunReport { TimeZone = Berlin }.Write(run), new RunReport { TimeZone = Berlin }.Write(run));
    }

    [Fact]
    public void ALongChecklistGoesOnToMorePages()
    {
        var items = string.Join('\n', Enumerable.Range(1, 80).Select(i => $"- Item {i} {{text, optional}}"));
        var run = Run() with { Definition = ChecklistParser.Parse(items).Definition!.ToJson() };

        var content = Contents(new RunReport { TimeZone = Berlin }.Write(run));

        Assert.Matches(@"\(Page 2 of [2-9]\) Tj", content);
    }

    [Theory]
    [InlineData("Größe € – ok", new byte[] { 0x47, 0x72, 0xf6, 0xdf, 0x65, 0x20, 0x80, 0x20, 0x96, 0x20, 0x6f, 0x6b })]
    [InlineData("✓", new byte[] { 0x3f })]
    public void EncodesWinAnsi(string text, byte[] expected) => Assert.Equal(expected, PdfDocument.Encode(text));

    [Fact]
    public void WrapsAtSpacesWithinTheWidth()
    {
        var lines = PdfDocument.Wrap(PdfFont.Regular, 10, "One pallet with torn wrapping; goods fine, rewrapped.", 100);

        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(PdfDocument.Width(PdfFont.Regular, 10, l) <= 100));
        Assert.Equal("One pallet with torn wrapping; goods fine, rewrapped.", string.Join(' ', lines));
    }

    // every object the cross-reference table names starts at its offset
    private static void AssertCrossReferences(string pdf)
    {
        var xref = int.Parse(pdf[(pdf.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        var table = pdf[xref..].Split('\n');
        Assert.Equal("xref", table[0]);
        var count = int.Parse(table[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 1; i < count; i++)
        {
            var offset = int.Parse(table[2 + i][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i} 0 obj", pdf[offset..], StringComparison.Ordinal);
        }
    }

    // the pages' content streams, decompressed
    private static string Contents(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var all = new StringBuilder();
        var at = 0;
        while ((at = text.IndexOf("stream\n", at, StringComparison.Ordinal)) >= 0)
        {
            var start = at + 7;
            var end = text.IndexOf("\nendstream", start, StringComparison.Ordinal);
            using var zlib = new ZLibStream(new MemoryStream(pdf, start, end - start), CompressionMode.Decompress);
            using var reader = new StreamReader(zlib, Encoding.Latin1);
            all.Append(reader.ReadToEnd());
            at = end + "\nendstream".Length;
        }
        return all.ToString();
    }
}
