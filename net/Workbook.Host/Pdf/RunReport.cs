using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Workbook.Language;

namespace Workbook.Hosting.Pdf;

/// <summary>
/// A filled-in checklist as a PDF, laid out with QuestPDF: the title, a box with the delivery and who checked it, then every
/// section with its items in two columns (the item, the answer), deviations shaded with what was expected and the note, and
/// on every page a footer with the page number. What it says is <see cref="RunReportContent"/>. The fonts are QuestPDF's
/// bundled Lato, never the machine's, and the document's dates are the run's, so the same run gives the same bytes.
/// </summary>
public static class RunReport
{
    private const float AnswerWidth = 170;
    // QuestPDF bundles Lato; with UseSystemFonts off it is the only family there is
    // a photo's box in the report, in points (4:3)
    private const float PhotoWidth = 150;

    private static readonly Color Muted = Colors.Grey.Darken1;
    private static readonly Color Rule = Colors.Grey.Lighten2;

    /// <summary>
    /// Sets QuestPDF's licence from <c>Workbook:QuestPdfLicense</c>: <c>Community</c> (the default), <c>Professional</c> or
    /// <c>Enterprise</c>. The Community licence is free only for an organisation that qualifies (docs/decisions.md W-12).
    /// Also makes the output independent of the machine: no system fonts, a missing glyph drawn as a fallback, not thrown.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <exception cref="InvalidOperationException">An unknown licence name.</exception>
    public static void Configure(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var name = configuration["Workbook:QuestPdfLicense"] is { Length: > 0 } configured ? configured : nameof(LicenseType.Community);
        QuestPDF.Settings.License = name switch
        {
            nameof(LicenseType.Community) => LicenseType.Community,
            nameof(LicenseType.Professional) => LicenseType.Professional,
            nameof(LicenseType.Enterprise) => LicenseType.Enterprise,
            _ => throw new InvalidOperationException(
                $"Workbook:QuestPdfLicense is \"{name}\"; write Community, Professional or Enterprise."),
        };
        QuestPDF.Settings.UseSystemFonts = false;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;
    }

    /// <summary>Writes the report of a run.</summary>
    /// <param name="run">The run as its view shows it.</param>
    /// <param name="zone">The time zone of the report's times.</param>
    /// <param name="photos">The photos of each answer key, oldest first; none when left out.</param>
    /// <param name="trail">Whether it ends with the audit trail; earlier answers, struck through with their reasons, are always in it.</param>
    /// <returns>The PDF's bytes.</returns>
    /// <param name="elsewhere">For answers of <c>unique across runs</c> questions: the other runs that gave them.</param>
    public static byte[] Write(RunDetails run, TimeZoneInfo zone, IReadOnlyDictionary<string, IReadOnlyList<byte[]>>? photos = null,
        bool trail = false, IReadOnlyDictionary<string, IReadOnlyList<OtherRun>>? elsewhere = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        var content = RunReportContent.From(run, zone, photos, trail, elsewhere);
        var stamp = run.CompletedAt.GetValueOrDefault(run.StartedAt);
        return Document
            .Create(document => document.Page(page => Page(page, content)))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{run.Title.Value} – {run.Reference.Value}",
                Subject = trail ? "Filled-in checklist with audit trail" : "Filled-in checklist",
                Author = run.PerformedBy.Value,
                Creator = "Tarol Workbook",
                Producer = "Tarol Workbook",
                CreationDate = stamp,
                ModifiedDate = stamp,
            })
            .GeneratePdf();
    }

    private static void Page(PageDescriptor page, RunReportContent content)
    {
        page.Size(PageSizes.A4);
        page.Margin(42);
        page.DefaultTextStyle(text => text.FontFamily("Lato").FontSize(10).LineHeight(1.25f));
        if (content.Test)
        {
            page.Header().PaddingBottom(8).Background(Colors.Amber.Lighten3).Padding(5).AlignCenter()
                .Text("TEST RUN – tries out a new version of the checklist, no record of a delivery").Bold();
        }
        page.Content().Column(column =>
        {
            column.Spacing(4);
            column.Item().Text(content.Title).FontSize(17).Bold();
            column.Item().PaddingVertical(6).Element(box => Fields(box, content.Fields));
            if (content.Known is { Count: > 0 } known)
                column.Item().PaddingBottom(4).Element(part => Known(part, "Known about the asset at the start", known));
            if (content.Changed is { Count: > 0 } changed)
                column.Item().PaddingBottom(4).Element(part => Known(part, "Changed on the asset by this checklist", changed));
            if (content.Summary is { Count: > 0 } summary)
                column.Item().PaddingBottom(4).Element(part => Summary(part, summary));
            foreach (var section in content.Sections)
                column.Item().Element(part => Section(part, section));
            if (content.Trail is { } trail)
                column.Item().PaddingTop(14).Element(part => Trail(part, trail));
        });
        page.Footer().BorderTop(0.5f).BorderColor(Rule).PaddingTop(4).Row(row =>
        {
            row.RelativeItem().Text(content.Footer).FontSize(8).FontColor(Muted);
            row.AutoItem().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(8).FontColor(Muted));
                text.Span("Page ");
                text.CurrentPageNumber();
                text.Span(" of ");
                text.TotalPages();
            });
        });
    }

    private static void Fields(IContainer container, IReadOnlyList<ReportField> fields) =>
        container.Background(Colors.Grey.Lighten4).Padding(8).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(110);
                columns.RelativeColumn();
            });
            foreach (var field in fields)
            {
                table.Cell().PaddingVertical(1).Text(field.Label).Bold();
                table.Cell().PaddingVertical(1).Text(field.Value);
            }
        });

    // what was known about the asset before the checks, so a damage noted here can be told from an earlier one
    private static void Known(IContainer container, string title, IReadOnlyList<ReportField> known) => container.Column(column =>
    {
        column.Item().BorderBottom(0.8f).PaddingBottom(2).Text(title).FontSize(12).Bold();
        foreach (var field in known)
        {
            column.Item().ShowEntire().BorderBottom(0.3f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(4).Row(row =>
            {
                row.ConstantItem(AnswerWidth).PaddingRight(8).Text(field.Label);
                row.RelativeItem().Text(field.Value);
            });
        }
    });

    // what the checklist calculates, above the answers; a For each's times three to a row
    private static void Summary(IContainer container, IReadOnlyList<SummaryResult> lines) => container.Column(column =>
    {
        column.Item().BorderBottom(0.8f).PaddingBottom(2).Text("Summary").FontSize(12).Bold();
        foreach (var line in lines)
        {
            column.Item().ShowEntire().BorderBottom(0.3f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(4).Row(row =>
            {
                row.RelativeItem().PaddingRight(8).Text(line.Label);
                row.ConstantItem(AnswerWidth).Column(value =>
                {
                    if (line.Value is { } shown)
                        value.Item().Text(shown).Bold();
                    if (line.Detail is { } detail)
                        value.Item().Text(detail).FontSize(8).FontColor(Muted);
                });
            });
            foreach (var three in line.Parts.Chunk(3))
                column.Item().ShowEntire().PaddingLeft(14).PaddingVertical(2).Row(row =>
                {
                    foreach (var part in three)
                        row.RelativeItem().PaddingRight(6).Text(text =>
                        {
                            text.DefaultTextStyle(style => style.FontSize(9));
                            text.Span(part.Where + ": ");
                            text.Span(part.Value).Bold();
                            if (part.Detail is { } why)
                                text.Span($" ({why})").FontSize(8).FontColor(Muted);
                        });
                    for (var empty = three.Length; empty < 3; empty++)
                        row.RelativeItem();
                });
        }
    });

    private static void Section(IContainer container, ReportSection section) => container.Column(column =>
    {
        if (section.Title.Length > 0)
        {
            // the heading never stays alone at a page's foot
            column.Item().PaddingTop(10).ShowEntire().Column(heading =>
            {
                heading.Item().BorderBottom(0.8f).PaddingBottom(2).Text(section.Title).FontSize(12).Bold();
                if (section.Text is { } intro)
                    heading.Item().PaddingTop(2).Text(intro).Italic().FontSize(9).FontColor(Muted);
            });
        }
        else if (section.Text is { } text)
        {
            column.Item().PaddingTop(6).Text(text).Italic().FontSize(9).FontColor(Muted);
        }
        foreach (var item in section.Items)
            column.Item().ShowEntire().Element(row => Item(row, item));
    });

    // the audit trail: every step in order, who and when, a withdrawal with its reason
    private static void Trail(IContainer container, IReadOnlyList<ReportTrailRow> trail) => container.Column(column =>
    {
        column.Item().BorderBottom(0.8f).PaddingBottom(2).Text("Audit trail").FontSize(12).Bold();
        column.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(88);
                columns.ConstantColumn(62);
                columns.ConstantColumn(82);
                columns.RelativeColumn(2);
                columns.RelativeColumn(3);
            });
            table.Header(header =>
            {
                foreach (var title in new[] { "When", "Who", "What", "Question", "Value or reason" })
                    header.Cell().BorderBottom(0.5f).PaddingVertical(2).Text(title).FontSize(8).Bold();
            });
            foreach (var row in trail)
                foreach (var cell in new[] { row.At, row.By, row.Action, row.Question, row.Detail })
                    table.Cell().BorderBottom(0.3f).BorderColor(Rule).PaddingVertical(2).PaddingRight(4).Text(cell).FontSize(8);
        });
    });

    private static void Item(IContainer container, ReportItem item)
    {
        if (item.Heading)
        {
            container.PaddingLeft(item.Depth * 14).PaddingTop(6).PaddingBottom(2).PaddingHorizontal(4).Text(item.Label).Bold().FontSize(10);
            return;
        }
        var box = container.PaddingLeft(item.Depth * 14).BorderBottom(0.3f).BorderColor(Rule);
        if (item.Deviation is not null)
            box = box.Background(Colors.Grey.Lighten3);
        box.PaddingVertical(4).PaddingHorizontal(4).Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().PaddingRight(8).Text(item.Label);
                row.ConstantItem(AnswerWidth).Column(answer =>
                {
                    var text = answer.Item().Text(item.Answer);
                    if (item.Answered)
                        text.Bold();
                    else
                        text.FontColor(Muted);
                    answer.Item().Text(item.Stamp).FontSize(7).FontColor(Muted);
                });
            });
            if (item.Deviation is { } deviation)
                column.Item().PaddingTop(2).Text(deviation).FontSize(8).Bold();
            if (item.Note is { } note)
                column.Item().PaddingTop(1).Text("Note: " + note).Italic();
            // earlier answers, struck through so they stay readable, each with why and by whom it changed
            foreach (var change in item.Changes ?? [])
                column.Item().PaddingTop(2).Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Muted));
                    text.Span(change.Was).Strikethrough();
                    text.Span($"  (given {change.Given}; changed {change.Changed}, reason: {change.Reason})");
                });
            // photos three to a row, each fitted into its box
            foreach (var three in (item.Photos ?? []).Chunk(3))
                column.Item().PaddingTop(4).Row(row =>
                {
                    foreach (var photo in three)
                        row.ConstantItem(PhotoWidth).PaddingRight(6).Height(PhotoWidth * 3 / 4).Image(photo).FitArea();
                });
        });
    }
}
