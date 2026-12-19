using System.Globalization;
using Workbook.Language;

namespace Workbook.Hosting.Pdf;

/// <summary>
/// A filled-in checklist as a PDF: the checklist, its version, the delivery and who checked it, then every section with the
/// items that showed and their answers; deviations stand out with their notes. Items a condition hid are left out, as the
/// worker never saw them. Times are in <see cref="TimeZone"/>.
/// </summary>
public sealed class RunReport
{
    private const double Left = 50;
    private const double Right = PdfDocument.PageWidth - 50;
    private const double Top = 56;
    private const double Bottom = PdfDocument.PageHeight - 60;
    private const double AnswerX = 360;
    private const double Body = 10;
    private const double Small = 8;

    private readonly PdfDocument pdf = new();
    private double y;

    /// <summary>The time zone the report's times are written in.</summary>
    public required TimeZoneInfo TimeZone { get; init; }

    /// <summary>Writes the report of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <returns>The PDF's bytes.</returns>
    public byte[] Write(RunDetails run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var definition = ChecklistDefinition.FromJson(run.Definition);
        var answers = run.Answers.ToDictionary(a => a.Item.Value, StringComparer.Ordinal);
        var values = answers.ToDictionary(a => a.Key, a => a.Value.Value.Value, StringComparer.Ordinal);

        pdf.AddPage();
        y = Top;
        Header(run);
        foreach (var section in definition.Sections)
        {
            if (section.Title.Length > 0)
            {
                Room(46);
                y += 18;
                pdf.Text(Left, y, PdfFont.Bold, 12, section.Title);
                y += 6;
                pdf.Line(Left, y, Right, y, 0.8, 0.3);
                y += 4;
            }
            if (section.Text is { } text)
                Paragraph(text, PdfFont.Italic, Small, 0.35);
            foreach (var item in section.Items)
                Item(item, 0, answers, values);
        }
        Footer(run);
        return pdf.ToBytes($"{run.Title.Value} – {run.Reference.Value}");
    }

    private void Header(RunDetails run)
    {
        foreach (var line in PdfDocument.Wrap(PdfFont.Bold, 16, run.Title.Value, Right - Left))
        {
            y += 18;
            pdf.Text(Left, y, PdfFont.Bold, 16, line);
        }
        y += 8;
        var state = run.State switch
        {
            RunState.Completed => "Completed",
            RunState.Cancelled => "Cancelled",
            _ => "In progress (not completed)",
        };
        var rows = new List<(string, string)>
        {
            ("Reference", run.Reference.Value),
            ("Customer", run.Customer.Map(c => c.Value).GetValueOrDefault("—")),
            ("Checklist version", run.ChecklistVersion.ToString(CultureInfo.InvariantCulture)),
            ("Checked by", run.PerformedBy.Value),
            ("Started", Time(run.StartedAt)),
            ("Completed", run.CompletedAt.Map(Time).GetValueOrDefault("—")),
            ("Status", state),
            ("Deviations", run.Deviations.ToString(CultureInfo.InvariantCulture)),
        };
        if (run.CancelReason.TryGetValue(out Reason reason))
            rows.Add(("Cancelled because", reason.Value));
        var height = rows.Sum(r => 13 * PdfDocument.Wrap(PdfFont.Regular, Body, r.Item2, Right - Left - 110).Count) + 10;
        pdf.Box(Left, y, Right - Left, height, 0.95);
        y += 4;
        foreach (var (label, value) in rows)
        {
            var lines = PdfDocument.Wrap(PdfFont.Regular, Body, value, Right - Left - 110);
            y += 13;
            pdf.Text(Left + 8, y, PdfFont.Bold, Body, label);
            pdf.Text(Left + 110, y, PdfFont.Regular, Body, lines[0]);
            foreach (var more in lines.Skip(1))
            {
                y += 13;
                pdf.Text(Left + 110, y, PdfFont.Regular, Body, more);
            }
        }
        y += 10;
    }

    private void Item(Item item, int depth, IReadOnlyDictionary<string, Answer> answers, IReadOnlyDictionary<string, string> values)
    {
        var indent = Left + depth * 14;
        var labelWidth = AnswerX - indent - 10;
        var labels = PdfDocument.Wrap(PdfFont.Regular, Body, item.Label + (item.Optional ? " (optional)" : ""), labelWidth);
        answers.TryGetValue(item.Key, out var answer);
        var shown = answer is null ? "—" : Shown(item, answer.Value.Value);
        var answerLines = PdfDocument.Wrap(PdfFont.Bold, Body, shown, Right - AnswerX);
        var deviation = answer is not null && answer.Deviation;
        var noteLines = answer?.Note.TryGetValue(out Note note) == true
            ? PdfDocument.Wrap(PdfFont.Italic, Body, "Note: " + note.Value, Right - indent - 10)
            : [];
        var lines = Math.Max(labels.Count, answerLines.Count) + (deviation ? 1 : 0) + noteLines.Count + 1;
        Room(lines * 13 + 6);

        if (deviation)
            pdf.Box(indent - 4, y + 2, Right - indent + 4, lines * 13 + 2, 0.9);
        for (var i = 0; i < Math.Max(labels.Count, answerLines.Count); i++)
        {
            y += 13;
            if (i < labels.Count)
                pdf.Text(indent, y, PdfFont.Regular, Body, labels[i]);
            if (i < answerLines.Count)
                pdf.Text(AnswerX, y, answer is null ? PdfFont.Regular : PdfFont.Bold, Body, answerLines[i], answer is null ? 0.5 : 0);
        }
        if (deviation)
        {
            y += 13;
            pdf.Text(indent, y, PdfFont.Bold, Small, "DEVIATION" + Expected(item));
        }
        foreach (var line in noteLines)
        {
            y += 13;
            pdf.Text(indent, y, PdfFont.Italic, Body, line);
        }
        y += 11;
        var by = answer is null ? (item.Optional ? "not answered (optional)" : "not answered") : $"{Time(answer.At)}";
        pdf.Text(AnswerX, y, PdfFont.Regular, Small - 1, by, 0.45);
        y += 4;
        pdf.Line(indent, y, Right, y, 0.3, 0.85);

        foreach (var child in item.Children.Where(c => ChecklistAnswers.Shows(item, c, values)))
            Item(child, depth + 1, answers, values);
    }

    private static string Shown(Item item, string value) => item.Kind switch
    {
        ItemKind.Check => "Done",
        ItemKind.YesNo => value == "yes" ? "Yes" : "No",
        ItemKind.Number => item.Unit is { } unit ? $"{value} {unit}" : value,
        ItemKind.ManyOf => string.Join(", ", ChecklistAnswers.Many(value)),
        _ => value,
    };

    private static string Expected(Item item) => item.Kind switch
    {
        ItemKind.Number or ItemKind.Count => (item.Min, item.Max) switch
        {
            ({ } min, { } max) => $" (expected {N(min)} to {N(max)}{Unit(item)})",
            ({ } min, null) => $" (expected at least {N(min)}{Unit(item)})",
            (null, { } max) => $" (expected at most {N(max)}{Unit(item)})",
            _ => "",
        },
        ItemKind.YesNo or ItemKind.OneOf when item.Expect.Count > 0 => $" (expected {string.Join(" or ", item.Expect)})",
        _ => "",
    };

    private static string Unit(Item item) => item.Unit is { } unit ? " " + unit : "";

    private static string N(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private void Paragraph(string text, PdfFont font, double size, double grey)
    {
        foreach (var line in PdfDocument.Wrap(font, size, text, Right - Left))
        {
            Room(12);
            y += 11;
            pdf.Text(Left, y, font, size, line, grey);
        }
        y += 2;
    }

    // a new page when the next block doesn't fit
    private void Room(double height)
    {
        if (y + height <= Bottom)
            return;
        pdf.AddPage();
        y = Top;
    }

    private void Footer(RunDetails run)
    {
        var zone = TimeZone.Id;
        for (var i = 0; i < pdf.PageCount; i++)
        {
            pdf.SelectPage(i);
            var y0 = PdfDocument.PageHeight - 34;
            pdf.Line(Left, y0 - 12, Right, y0 - 12, 0.3, 0.7);
            pdf.Text(Left, y0, PdfFont.Regular, Small, $"{run.Title.Value} · {run.Reference.Value} · times in {zone}", 0.4);
            var pageText = $"Page {i + 1} of {pdf.PageCount}";
            pdf.Text(Right - PdfDocument.Width(PdfFont.Regular, Small, pageText), y0, PdfFont.Regular, Small, pageText, 0.4);
        }
    }

    private string Time(DateTimeOffset time) =>
        TimeZoneInfo.ConvertTime(time, TimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
