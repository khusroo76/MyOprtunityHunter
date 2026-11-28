using Openize.Words;
using Openize.Words.IElements;
using ShapeCrawler;
using ShapeCrawler.Presentations;
using DocxBody = Openize.Words.Body;
using DocxDocument = Openize.Words.Document;
using DocxParagraph = Openize.Words.IElements.Paragraph;
using DocxRun = Openize.Words.IElements.Run;
using DocxTable = Openize.Words.IElements.Table;

namespace OpportunityHunter;

/// <summary>
/// Renders an approved <see cref="ProposalDocument"/> into a Word document and a PowerPoint summary.
/// </summary>
/// <remarks>
/// Two library limits are handled deliberately rather than silently: Openize ships a template whose numbering part
/// has no abstract numbering definitions, so <c>Paragraph.IsBullet</c> produces no visible list marker (verified: no
/// <c>w:numPr</c> in the output), and the library exposes no page-break primitive. Deliverable bullets therefore use a
/// literal bullet character, and the title page is a centred cover block at the top of page one.
/// </remarks>
public sealed class DocumentService
{
    private const string BodyFont = "Calibri";
    private const string TextColor = "000000";
    private const string BulletPrefix = "\u2022 ";
    private const int BodyFontSize = 11;
    private const int HeadingFontSize = 16;
    private const int TitleFontSize = 26;
    private const int CoverSpacerParagraphs = 6;
    private const int TableColumnWidth = 4000;

    private const int SlideWidthPoints = 960;
    private const int SlideHeightPoints = 540;
    private const int SlideMarginX = 60;
    private const int SlideTextWidth = SlideWidthPoints - (SlideMarginX * 2);
    private const int SlideHeadingTop = 40;
    private const int SlideHeadingHeight = 60;
    private const int SlideBodyTop = 120;
    private const int SlideBodyHeight = 360;
    private const int SlideBodyCharacterLimit = 700;
    private const int SlideBulletCharacterLimit = 150;
    private const int MaxSlideBullets = 7;
    private const int MaxSlideTimelineRows = 7;
    private const int SlidePlaceholderCharacterLimit = 300;
    private const string FullTextNote = "... Full text is in the attached DOCX.";

    /// <summary>
    /// Writes the proposal as a Word document with a cover block, section headings, a bulleted deliverable list and a
    /// two-column timeline table.
    /// </summary>
    /// <param name="document">The approved proposal.</param>
    /// <param name="outputPath">The .docx file to create; its directory is created when missing.</param>
    /// <param name="ct">Cancellation token checked before and after the work.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="outputPath"/> is null, empty, or whitespace.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled.</exception>
    public async Task GenerateDocxAsync(ProposalDocument document, string outputPath, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ct.ThrowIfCancellationRequested();

        await Task.Run(() => GenerateDocx(document, outputPath, ct), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the proposal as a six-slide PowerPoint summary.
    /// </summary>
    /// <param name="document">The approved proposal.</param>
    /// <param name="outputPath">The .pptx file to create; its directory is created when missing.</param>
    /// <param name="ct">Cancellation token checked before and after the work.</param>
    /// <returns>A task that completes when the file has been written.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="outputPath"/> is null, empty, or whitespace.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled.</exception>
    public async Task GeneratePptxAsync(ProposalDocument document, string outputPath, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ct.ThrowIfCancellationRequested();

        await Task.Run(() => GeneratePptx(document, outputPath, ct), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds and saves the Word document. Every element is guarded, so one failing element only produces a warning.
    /// </summary>
    /// <param name="document">The approved proposal.</param>
    /// <param name="outputPath">The file to write.</param>
    /// <param name="ct">Cancellation token checked before saving.</param>
    private static void GenerateDocx(ProposalDocument document, string outputPath, CancellationToken ct)
    {
        using var word = new DocxDocument();
        var body = new DocxBody(word);

        AppendCover(body, document);

        AppendHeading(body, "Executive Summary");
        AppendBodyText(body, document.ExecutiveSummary, "executive summary");

        AppendHeading(body, "Our Approach");
        AppendBodyText(body, document.OurApproach, "our approach");

        AppendHeading(body, "Deliverables");
        foreach (string deliverable in document.Deliverables)
        {
            GuardDocx("a deliverable bullet", () =>
            {
                var bullet = new DocxParagraph();
                bullet.AddRun(CreateRun(BulletPrefix + deliverable.Trim(), BodyFontSize, bold: false));
                body.AppendChild(bullet);
            });
        }

        AppendHeading(body, "Timeline");
        AppendTimelineTable(body, document.Timeline);

        AppendHeading(body, "Pricing");
        AppendBodyText(body, document.Pricing, "pricing");

        AppendHeading(body, "Terms");
        AppendBodyText(body, document.Terms, "terms");

        ct.ThrowIfCancellationRequested();

        string? directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        word.Save(outputPath);
    }

    /// <summary>
    /// Writes the centred title block that opens the document.
    /// </summary>
    /// <param name="body">The document body receiving the block.</param>
    /// <param name="document">The proposal whose title, client and date are shown.</param>
    private static void AppendCover(DocxBody body, ProposalDocument document)
    {
        AppendCoverLine(body, document.Title, TitleFontSize, bold: true, "the title");
        AppendCoverLine(body, document.Client, 14, bold: false, "the client name");
        AppendCoverLine(body, document.Date, 12, bold: false, "the date");

        GuardDocx("the cover spacing", () =>
        {
            for (int i = 0; i < CoverSpacerParagraphs; i++)
            {
                body.AppendChild(new DocxParagraph());
            }
        });
    }

    /// <summary>
    /// Appends one centred line of the cover block.
    /// </summary>
    /// <param name="body">The document body receiving the line.</param>
    /// <param name="text">The line text.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <param name="bold">Whether the line is bold.</param>
    /// <param name="description">The element name used in a warning.</param>
    private static void AppendCoverLine(DocxBody body, string text, int fontSize, bool bold, string description)
    {
        GuardDocx(description, () =>
        {
            var paragraph = new DocxParagraph { Alignment = ParagraphAlignment.Center };
            paragraph.AddRun(CreateRun(text, fontSize, bold));
            body.AppendChild(paragraph);
        });
    }

    /// <summary>
    /// Appends a section heading using the Word heading style, in black so no theme colour is introduced.
    /// </summary>
    /// <param name="body">The document body receiving the heading.</param>
    /// <param name="text">The heading text.</param>
    private static void AppendHeading(DocxBody body, string text)
    {
        GuardDocx($"the '{text}' heading", () =>
        {
            var paragraph = new DocxParagraph { Style = Headings.Heading1 };
            paragraph.AddRun(CreateRun(text, HeadingFontSize, bold: true));
            body.AppendChild(paragraph);
        });
    }

    /// <summary>
    /// Appends free text as one paragraph per line, so model output that spans lines stays readable.
    /// </summary>
    /// <param name="body">The document body receiving the text.</param>
    /// <param name="text">The text to append.</param>
    /// <param name="description">The section name used in a warning.</param>
    private static void AppendBodyText(DocxBody body, string text, string description)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');

        foreach (string line in lines)
        {
            GuardDocx(description, () =>
            {
                var paragraph = new DocxParagraph();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    paragraph.AddRun(CreateRun(line.Trim(), BodyFontSize, bold: false));
                }

                body.AppendChild(paragraph);
            });
        }
    }

    /// <summary>
    /// Appends the timeline as a two-column table with a Phase/Duration header row.
    /// </summary>
    /// <param name="body">The document body receiving the table.</param>
    /// <param name="timeline">The timeline rows.</param>
    private static void AppendTimelineTable(DocxBody body, IReadOnlyList<TimelinePhase> timeline)
    {
        GuardDocx("the timeline table", () =>
        {
            var table = new DocxTable(timeline.Count + 1, 2);
            table.Column.Width = TableColumnWidth;

            try
            {
                table.Style = "TableGrid";
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[warning] DOCX: could not apply the table grid style: {ex.Message}");
            }

            int rowIndex = 0;
            foreach (Row row in table.Rows)
            {
                if (rowIndex == 0)
                {
                    GuardDocx("the timeline header", () =>
                    {
                        WriteCell(row, 0, "Phase", bold: true);
                        WriteCell(row, 1, "Duration", bold: true);
                    });
                }
                else
                {
                    TimelinePhase phase = timeline[rowIndex - 1];
                    GuardDocx($"timeline row {rowIndex}", () =>
                    {
                        WriteCell(row, 0, phase.Phase, bold: false);
                        WriteCell(row, 1, phase.Duration, bold: false);
                    });
                }

                rowIndex++;
            }

            body.AppendChild(table);
        });
    }

    /// <summary>
    /// Writes text into one table cell, reusing the cell's built-in empty paragraph so no blank line appears.
    /// </summary>
    /// <param name="row">The row to write into.</param>
    /// <param name="index">The zero-based column index.</param>
    /// <param name="text">The cell text.</param>
    /// <param name="bold">Whether the text is bold.</param>
    private static void WriteCell(Row row, int index, string text, bool bold)
    {
        if (index < 0 || index >= row.Cells.Count)
        {
            Console.Error.WriteLine($"[warning] DOCX: the timeline row has no column {index}; the cell was skipped.");
            return;
        }

        Cell cell = row.Cells[index];
        bool hasParagraph = cell.Paragraphs.Count > 0;
        DocxParagraph paragraph = hasParagraph ? cell.Paragraphs[0] : new DocxParagraph();

        paragraph.AddRun(CreateRun(text, BodyFontSize, bold));

        if (!hasParagraph)
        {
            cell.Paragraphs.Add(paragraph);
        }
    }

    /// <summary>
    /// Builds and saves the six-slide PowerPoint summary. Each slide is guarded, so one failing slide leaves the
    /// remaining slides intact and prints a warning.
    /// </summary>
    /// <param name="document">The approved proposal.</param>
    /// <param name="outputPath">The file to write.</param>
    /// <param name="ct">Cancellation token checked before saving.</param>
    private static void GeneratePptx(ProposalDocument document, string outputPath, CancellationToken ct)
    {
        using var presentation = new Presentation(draft =>
        {
            AddTitleSlide(draft, document);
            AddTextSlide(draft, "Executive Summary", document.ExecutiveSummary);
            AddTextSlide(draft, "Our Approach", document.OurApproach);
            AddDeliverablesSlide(draft, document.Deliverables);
            AddTimelineSlide(draft, document.Timeline);
            AddPricingAndTermsSlide(draft, document.Pricing, document.Terms);
        });

        ct.ThrowIfCancellationRequested();

        presentation.SlideWidth = SlideWidthPoints;
        presentation.SlideHeight = SlideHeightPoints;

        string? directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        presentation.Save(outputPath);
    }

    /// <summary>
    /// Adds slide 1: the proposal title, client and date.
    /// </summary>
    /// <param name="draft">The presentation being built.</param>
    /// <param name="document">The approved proposal.</param>
    private static void AddTitleSlide(DraftPresentation draft, ProposalDocument document)
    {
        string title = Truncate(document.Title, 120, out _);
        string subtitle = Truncate($"{document.Client} | {document.Date}", 140, out _);

        GuardPptx("the title slide", () => draft.Slide(slide => slide
            .TextShape(box => box.X(SlideMarginX).Y(170).Width(SlideTextWidth).Height(140)
                .TextBox(title).Font(font => font.Size(36).Bold()))
            .TextShape(box => box.X(SlideMarginX).Y(320).Width(SlideTextWidth).Height(60)
                .TextBox(subtitle).Font(font => font.Size(20)))));
    }

    /// <summary>
    /// Adds a slide with a heading and one body text block, truncated to a readable length.
    /// </summary>
    /// <param name="draft">The presentation being built.</param>
    /// <param name="heading">The slide heading.</param>
    /// <param name="body">The body text.</param>
    private static void AddTextSlide(DraftPresentation draft, string heading, string body)
    {
        string bodyText = Truncate(body, SlideBodyCharacterLimit, out bool truncated);

        GuardPptx($"the '{heading}' slide", () => draft.Slide(slide =>
        {
            AddSlideHeading(slide, heading);

            slide.TextShape(box => box.X(SlideMarginX).Y(SlideBodyTop).Width(SlideTextWidth).Height(SlideBodyHeight)
                .TextBox(shape => shape.Paragraph(paragraph => paragraph.Text(bodyText).Font(font => font.Size(16)))));

            if (truncated)
            {
                AddSlideNote(slide, SlideBodyTop + SlideBodyHeight);
            }
        }));
    }

    /// <summary>
    /// Adds the deliverables slide as a bulleted list, capped at a readable number of bullets.
    /// </summary>
    /// <param name="draft">The presentation being built.</param>
    /// <param name="deliverables">The deliverable items.</param>
    private static void AddDeliverablesSlide(DraftPresentation draft, IReadOnlyList<string> deliverables)
    {
        bool truncated = deliverables.Count > MaxSlideBullets;
        var bullets = new List<string>();

        foreach (string item in deliverables.Take(MaxSlideBullets))
        {
            string line = Truncate(item, SlideBulletCharacterLimit, out bool cut);
            truncated |= cut;
            bullets.Add(line);
        }

        GuardPptx("the deliverables slide", () => draft.Slide(slide =>
        {
            AddSlideHeading(slide, "Deliverables");

            slide.TextShape(box => box.X(SlideMarginX).Y(SlideBodyTop).Width(SlideTextWidth).Height(SlideBodyHeight)
                .TextBox(shape =>
                {
                    foreach (string line in bullets)
                    {
                        shape.Paragraph(paragraph => paragraph.Text(line).BulletedList().Font(font => font.Size(16)));
                    }

                    if (truncated)
                    {
                        shape.Paragraph(paragraph => paragraph.Text(FullTextNote).Font(font => font.Size(12)));
                    }
                }));
        }));
    }

    /// <summary>
    /// Adds the timeline slide as a two-column table, capped at a readable number of rows.
    /// </summary>
    /// <param name="draft">The presentation being built.</param>
    /// <param name="timeline">The timeline rows.</param>
    private static void AddTimelineSlide(DraftPresentation draft, IReadOnlyList<TimelinePhase> timeline)
    {
        bool truncated = timeline.Count > MaxSlideTimelineRows;
        List<TimelinePhase> rows = timeline.Take(MaxSlideTimelineRows).ToList();

        GuardPptx("the timeline slide", () => draft.Slide(slide =>
        {
            AddSlideHeading(slide, "Timeline");

            slide.TableShape(tableShape => tableShape.X(SlideMarginX).Y(SlideBodyTop).Table(table =>
            {
                table.Columns(2);
                table.Row(row => row.Cell(cell => cell.TextBox("Phase")).Cell(cell => cell.TextBox("Duration")));

                foreach (TimelinePhase phase in rows)
                {
                    string phaseText = Truncate(phase.Phase, 60, out _);
                    string durationText = Truncate(phase.Duration, 40, out _);
                    table.Row(row => row.Cell(cell => cell.TextBox(phaseText)).Cell(cell => cell.TextBox(durationText)));
                }
            }));

            if (truncated)
            {
                AddSlideNote(slide, SlideBodyTop + SlideBodyHeight);
            }
        }));
    }

    /// <summary>
    /// Adds the pricing and terms slide as two separate text blocks, keeping the placeholders as they are.
    /// </summary>
    /// <param name="draft">The presentation being built.</param>
    /// <param name="pricing">The pricing text.</param>
    /// <param name="terms">The terms text.</param>
    private static void AddPricingAndTermsSlide(DraftPresentation draft, string pricing, string terms)
    {
        string pricingText = Truncate(pricing, SlidePlaceholderCharacterLimit, out bool pricingTruncated);
        string termsText = Truncate(terms, SlidePlaceholderCharacterLimit, out bool termsTruncated);

        GuardPptx("the pricing and terms slide", () => draft.Slide(slide =>
        {
            AddSlideHeading(slide, "Pricing and Terms");

            slide.TextShape(box => box.X(SlideMarginX).Y(SlideBodyTop).Width(SlideTextWidth).Height(130)
                .TextBox(shape => shape
                    .Paragraph(paragraph => paragraph.Text("Pricing").Font(font => font.Size(18).Bold()))
                    .Paragraph(paragraph => paragraph.Text(pricingText).Font(font => font.Size(16)))));

            slide.TextShape(box => box.X(SlideMarginX).Y(SlideBodyTop + 150).Width(SlideTextWidth).Height(130)
                .TextBox(shape => shape
                    .Paragraph(paragraph => paragraph.Text("Terms").Font(font => font.Size(18).Bold()))
                    .Paragraph(paragraph => paragraph.Text(termsText).Font(font => font.Size(16)))));

            if (pricingTruncated || termsTruncated)
            {
                AddSlideNote(slide, SlideBodyTop + 300);
            }
        }));
    }

    /// <summary>
    /// Adds the bold heading shared by slides 2 to 6.
    /// </summary>
    /// <param name="slide">The slide receiving the heading.</param>
    /// <param name="heading">The heading text.</param>
    private static void AddSlideHeading(DraftSlide slide, string heading)
    {
        slide.TextShape(box => box.X(SlideMarginX).Y(SlideHeadingTop).Width(SlideTextWidth).Height(SlideHeadingHeight)
            .TextBox(heading).Font(font => font.Size(28).Bold()));
    }

    /// <summary>
    /// Adds the small note that points to the DOCX when slide text was shortened.
    /// </summary>
    /// <param name="slide">The slide receiving the note.</param>
    /// <param name="top">The vertical position in points.</param>
    private static void AddSlideNote(DraftSlide slide, int top)
    {
        slide.TextShape(box => box.X(SlideMarginX).Y(top).Width(SlideTextWidth).Height(40)
            .TextBox(FullTextNote).Font(font => font.Size(12)));
    }

    /// <summary>
    /// Shortens text to a maximum length without splitting a word, appending "..." when it was shortened.
    /// </summary>
    /// <param name="value">The text to shorten.</param>
    /// <param name="maxLength">The maximum number of characters to keep.</param>
    /// <param name="truncated">Whether the text had to be shortened.</param>
    /// <returns>The original text or a word-aligned prefix plus "...".</returns>
    private static string Truncate(string value, int maxLength, out bool truncated)
    {
        string normalized = value.ReplaceLineEndings(" ").Trim();
        if (normalized.Length <= maxLength)
        {
            truncated = false;
            return normalized;
        }

        int cut = normalized.LastIndexOf(' ', maxLength);
        truncated = true;
        return normalized[..(cut > 0 ? cut : maxLength)] + "...";
    }

    /// <summary>
    /// Runs a DOCX element addition, printing a warning instead of failing the whole document.
    /// </summary>
    /// <param name="description">The element being added, used in the warning.</param>
    /// <param name="action">The addition to run.</param>
    private static void GuardDocx(string description, Action action) => Guard("DOCX", description, action);

    /// <summary>
    /// Runs a PPTX element addition, printing a warning instead of failing the whole presentation.
    /// </summary>
    /// <param name="description">The element being added, used in the warning.</param>
    /// <param name="action">The addition to run.</param>
    private static void GuardPptx(string description, Action action) => Guard("PPTX", description, action);

    /// <summary>
    /// Runs an element addition and reports any failure as a warning on stderr.
    /// </summary>
    /// <param name="format">The file format the element belongs to.</param>
    /// <param name="description">The element being added.</param>
    /// <param name="action">The addition to run.</param>
    private static void Guard(string format, string description, Action action)
    {
        try
        {
            action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[warning] {format}: could not add {description}: {ex.Message}");
        }
    }

    /// <summary>
    /// Creates a run with the document's font, size, bold flag and black text colour.
    /// </summary>
    /// <param name="text">The run text.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <param name="bold">Whether the run is bold.</param>
    /// <returns>The configured run.</returns>
    private static DocxRun CreateRun(string text, int fontSize, bool bold) => new()
    {
        Text = text,
        FontFamily = BodyFont,
        FontSize = fontSize,
        Bold = bold,
        Color = TextColor,
    };
}
