using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpportunityHunter;

/// <summary>
/// One row of a proposal timeline: the phase name and how long it takes.
/// </summary>
public sealed record TimelinePhase
{
    /// <summary>Gets the phase name, for example "Discovery".</summary>
    [JsonPropertyName("phase")]
    public string Phase { get; init; } = string.Empty;

    /// <summary>Gets the duration text, for example "2 weeks".</summary>
    [JsonPropertyName("duration")]
    public string Duration { get; init; } = string.Empty;
}

/// <summary>
/// A structured consulting proposal returned by DeepSeek as JSON and rendered into DOCX, PPTX and email text.
/// </summary>
public sealed record ProposalDocument
{
    private const int EmailExcerptLength = 400;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Gets the proposal title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Gets the client name taken from the opportunity brief.</summary>
    [JsonPropertyName("client")]
    public string Client { get; init; } = string.Empty;

    /// <summary>Gets the proposal date as an ISO 8601 date string.</summary>
    [JsonPropertyName("date")]
    public string Date { get; init; } = string.Empty;

    /// <summary>Gets the executive summary text.</summary>
    [JsonPropertyName("executive_summary")]
    public string ExecutiveSummary { get; init; } = string.Empty;

    /// <summary>Gets the "Our Approach" text.</summary>
    [JsonPropertyName("our_approach")]
    public string OurApproach { get; init; } = string.Empty;

    /// <summary>Gets the deliverable items, one per bullet.</summary>
    [JsonPropertyName("deliverables")]
    public IReadOnlyList<string> Deliverables { get; init; } = Array.Empty<string>();

    /// <summary>Gets the timeline rows.</summary>
    [JsonPropertyName("timeline")]
    public IReadOnlyList<TimelinePhase> Timeline { get; init; } = Array.Empty<TimelinePhase>();

    /// <summary>Gets the pricing text, expected to be the [TO BE COMPLETED BY ME] placeholder.</summary>
    [JsonPropertyName("pricing")]
    public string Pricing { get; init; } = string.Empty;

    /// <summary>Gets the terms text, expected to be the [TO BE COMPLETED BY ME] placeholder.</summary>
    [JsonPropertyName("terms")]
    public string Terms { get; init; } = string.Empty;

    /// <summary>
    /// Parses the JSON DeepSeek returned for a proposal.
    /// </summary>
    /// <param name="json">The raw assistant reply, optionally wrapped in a markdown code fence.</param>
    /// <returns>The validated proposal.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="json"/> is null, empty, or whitespace.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the reply is not a JSON object, cannot be deserialized, or is missing a required field.
    /// </exception>
    public static ProposalDocument Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        string payload = ExtractJsonObject(json);

        ProposalDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<ProposalDocument>(payload, ReadOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"DeepSeek returned JSON that could not be parsed ({ex.Message}). Raw reply: {Shorten(payload)}", ex);
        }

        if (document is null)
        {
            throw new InvalidOperationException(
                $"DeepSeek returned the JSON literal 'null' instead of a proposal object. Raw reply: {Shorten(payload)}");
        }

        IReadOnlyList<string> problems = document.FindProblems();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"DeepSeek returned an incomplete proposal: {string.Join("; ", problems)}. Raw reply: {Shorten(payload)}");
        }

        return document;
    }

    /// <summary>
    /// Serializes this proposal back to the canonical JSON shape, which is what the revision prompt receives as context.
    /// </summary>
    /// <returns>Indented JSON using the snake_case field names DeepSeek is asked to produce.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, WriteOptions);

    /// <summary>
    /// Renders the proposal as readable plain text for the console review step.
    /// </summary>
    /// <returns>A sectioned plain-text proposal.</returns>
    public string ToPlainText()
    {
        var text = new StringBuilder();

        text.AppendLine(Title);
        text.AppendLine($"Client: {Client}");
        text.AppendLine($"Date: {Date}");
        text.AppendLine();

        AppendSection(text, "EXECUTIVE SUMMARY", ExecutiveSummary);
        AppendSection(text, "OUR APPROACH", OurApproach);

        text.AppendLine("DELIVERABLES");
        foreach (string deliverable in Deliverables)
        {
            text.AppendLine($"- {deliverable}");
        }

        text.AppendLine();
        text.AppendLine("TIMELINE");
        foreach (TimelinePhase phase in Timeline)
        {
            text.AppendLine($"- {phase.Phase}: {phase.Duration}");
        }

        text.AppendLine();
        AppendSection(text, "PRICING", Pricing);
        AppendSection(text, "TERMS", Terms);

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Builds the short plain-text body used for the email, which carries the documents as attachments.
    /// </summary>
    /// <param name="hasAttachments">Whether the DOCX and/or PPTX file is attached to the message.</param>
    /// <returns>A few lines of context plus a pointer to the attachments.</returns>
    public string ToEmailBody(bool hasAttachments)
    {
        var text = new StringBuilder();

        text.AppendLine(Title);
        text.AppendLine($"Client: {Client}");
        text.AppendLine($"Date: {Date}");
        text.AppendLine();
        text.AppendLine("Executive summary:");
        text.AppendLine(Excerpt(ExecutiveSummary, EmailExcerptLength));
        text.AppendLine();

        if (hasAttachments)
        {
            text.AppendLine("The full proposal is attached as a Word document and a PowerPoint summary.");
        }
        else
        {
            text.AppendLine("Deliverables:");
            foreach (string deliverable in Deliverables)
            {
                text.AppendLine($"- {deliverable}");
            }

            text.AppendLine();
            text.AppendLine($"Pricing: {Pricing}");
            text.AppendLine($"Terms: {Terms}");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Lists everything that is missing or empty, so the caller can report all problems in one message.
    /// </summary>
    /// <returns>The problems found, in field order.</returns>
    private IReadOnlyList<string> FindProblems()
    {
        var problems = new List<string>();

        AddBlankProblem(problems, Title, "title");
        AddBlankProblem(problems, Client, "client");
        AddBlankProblem(problems, Date, "date");
        AddBlankProblem(problems, ExecutiveSummary, "executive_summary");
        AddBlankProblem(problems, OurApproach, "our_approach");
        AddBlankProblem(problems, Pricing, "pricing");
        AddBlankProblem(problems, Terms, "terms");

        if (Deliverables.Count == 0)
        {
            problems.Add("'deliverables' is empty");
        }
        else if (Deliverables.Any(item => string.IsNullOrWhiteSpace(item)))
        {
            problems.Add("'deliverables' contains a blank item");
        }

        if (Timeline.Count == 0)
        {
            problems.Add("'timeline' is empty");
        }
        else if (Timeline.Any(phase => string.IsNullOrWhiteSpace(phase.Phase) || string.IsNullOrWhiteSpace(phase.Duration)))
        {
            problems.Add("a 'timeline' item is missing 'phase' or 'duration'");
        }

        return problems;
    }

    /// <summary>
    /// Records a problem when a required string field is missing or empty.
    /// </summary>
    /// <param name="problems">The problem list to append to.</param>
    /// <param name="value">The field value.</param>
    /// <param name="fieldName">The JSON field name to report.</param>
    private static void AddBlankProblem(List<string> problems, string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            problems.Add($"'{fieldName}' is missing or empty");
        }
    }

    /// <summary>
    /// Removes markdown code fences and any surrounding commentary, leaving the outermost JSON object.
    /// </summary>
    /// <param name="reply">The raw assistant reply.</param>
    /// <returns>The JSON object text.</returns>
    private static string ExtractJsonObject(string reply)
    {
        string trimmed = reply.Trim();

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            int firstLineEnd = trimmed.IndexOf('\n');
            if (firstLineEnd >= 0)
            {
                int closingFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
                trimmed = (closingFence > firstLineEnd
                    ? trimmed[(firstLineEnd + 1)..closingFence]
                    : trimmed[(firstLineEnd + 1)..]).Trim();
            }
        }

        int start = trimmed.IndexOf('{');
        int end = trimmed.LastIndexOf('}');
        return start >= 0 && end > start ? trimmed[start..(end + 1)] : trimmed;
    }

    /// <summary>
    /// Appends a heading, its body, and a blank line to the plain-text rendering.
    /// </summary>
    /// <param name="text">The builder receiving the text.</param>
    /// <param name="heading">The section heading.</param>
    /// <param name="value">The section body.</param>
    private static void AppendSection(StringBuilder text, string heading, string value)
    {
        text.AppendLine(heading);
        text.AppendLine(value);
        text.AppendLine();
    }

    /// <summary>
    /// Cuts text to a maximum length without splitting a word, appending an ellipsis when it was shortened.
    /// </summary>
    /// <param name="value">The text to shorten.</param>
    /// <param name="maxLength">The maximum number of characters to keep.</param>
    /// <returns>The original text or a word-aligned prefix plus "...".</returns>
    private static string Excerpt(string value, int maxLength)
    {
        string normalized = value.ReplaceLineEndings(" ").Trim();
        if (normalized.Length <= maxLength)
        {
            return normalized;
        }

        int cut = normalized.LastIndexOf(' ', maxLength);
        return normalized[..(cut > 0 ? cut : maxLength)] + "...";
    }

    /// <summary>
    /// Shortens raw text for inclusion in an exception message.
    /// </summary>
    /// <param name="value">The text to shorten.</param>
    /// <returns>The first 300 characters followed by an ellipsis when longer.</returns>
    private static string Shorten(string value) => value.Length <= 300 ? value : value[..300] + "...";
}
