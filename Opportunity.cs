namespace OpportunityHunter;

/// <summary>
/// A single consulting opportunity brief in the five-field labelled format produced by the DeepSeek prompt.
/// </summary>
public sealed record Opportunity
{
    /// <summary>Label that introduces the client field.</summary>
    public const string ClientLabel = "Client:";

    /// <summary>Label that introduces the background field.</summary>
    public const string BackgroundLabel = "Background:";

    /// <summary>Label that introduces the core requirements field.</summary>
    public const string CoreRequirementsLabel = "Core Requirements:";

    /// <summary>Label that introduces the budget range field.</summary>
    public const string BudgetRangeLabel = "Budget Range:";

    /// <summary>Label that introduces the deadline field.</summary>
    public const string DeadlineLabel = "Deadline:";

    private static readonly string[] Labels =
    [
        ClientLabel,
        BackgroundLabel,
        CoreRequirementsLabel,
        BudgetRangeLabel,
        DeadlineLabel,
    ];

    /// <summary>Gets the client the opportunity belongs to.</summary>
    public required string Client { get; init; }

    /// <summary>Gets the business background that motivates the opportunity.</summary>
    public required string Background { get; init; }

    /// <summary>Gets the core requirements, which may span several lines.</summary>
    public required string CoreRequirements { get; init; }

    /// <summary>Gets the budget range stated by the model, or a "to be confirmed" marker.</summary>
    public required string BudgetRange { get; init; }

    /// <summary>Gets the deadline stated by the model, or a "to be confirmed" marker.</summary>
    public required string Deadline { get; init; }

    /// <summary>
    /// Parses the labelled brief format requested from the model, tolerating markdown emphasis and multi-line values.
    /// </summary>
    /// <param name="brief">The raw model output.</param>
    /// <returns>The parsed opportunity.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="brief"/> is null, empty, or whitespace.</exception>
    /// <exception cref="FormatException">Thrown when one or more of the five labels is missing.</exception>
    public static Opportunity Parse(string brief)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(brief);

        var fields = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string label in Labels)
        {
            fields[label] = [];
        }

        List<string>? currentField = null;

        foreach (string rawLine in brief.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');

            if (TryMatchLabel(line, out string matchedLabel, out string inlineValue))
            {
                currentField = fields[matchedLabel];
                if (inlineValue.Length > 0)
                {
                    currentField.Add(inlineValue);
                }

                continue;
            }

            string trimmedLine = line.Trim();
            if (currentField is not null && trimmedLine.Length > 0)
            {
                currentField.Add(trimmedLine);
            }
        }

        List<string> missingLabels = Labels.Where(label => fields[label].Count == 0).ToList();
        if (missingLabels.Count > 0)
        {
            throw new FormatException(
                $"The opportunity brief is missing these labels: {string.Join(", ", missingLabels)}.");
        }

        return new Opportunity
        {
            Client = string.Join(" ", fields[ClientLabel]),
            Background = string.Join(" ", fields[BackgroundLabel]),
            CoreRequirements = string.Join(Environment.NewLine, fields[CoreRequirementsLabel]),
            BudgetRange = string.Join(" ", fields[BudgetRangeLabel]),
            Deadline = string.Join(" ", fields[DeadlineLabel]),
        };
    }

    /// <summary>
    /// Renders the opportunity back into the labelled brief format so it can be embedded in a later prompt.
    /// </summary>
    /// <returns>The brief as five labelled fields, one field per line group.</returns>
    public string ToBrief()
    {
        return string.Join(
            Environment.NewLine,
            $"{ClientLabel} {Client}",
            $"{BackgroundLabel} {Background}",
            $"{CoreRequirementsLabel} {CoreRequirements}",
            $"{BudgetRangeLabel} {BudgetRange}",
            $"{DeadlineLabel} {Deadline}");
    }

    /// <summary>
    /// Attempts to recognise one of the five labels at the start of a line, ignoring markdown decoration.
    /// </summary>
    /// <param name="line">A single line of model output.</param>
    /// <param name="label">The label that matched, when the method returns <see langword="true"/>.</param>
    /// <param name="inlineValue">Any value that follows the label on the same line.</param>
    /// <returns><see langword="true"/> when the line starts with a known label.</returns>
    private static bool TryMatchLabel(string line, out string label, out string inlineValue)
    {
        string candidate = line.Trim().TrimStart('*', '#', '-', ' ').TrimEnd('*', ' ').Trim();

        foreach (string knownLabel in Labels)
        {
            if (candidate.StartsWith(knownLabel, StringComparison.OrdinalIgnoreCase))
            {
                label = knownLabel;
                inlineValue = candidate[knownLabel.Length..].Trim().Trim('*').Trim();
                return true;
            }
        }

        label = string.Empty;
        inlineValue = string.Empty;
        return false;
    }
}
