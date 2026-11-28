using System.Globalization;
using System.Text;

namespace OpportunityHunter;

/// <summary>
/// Renders a list of <see cref="ProblemItem"/> values as the plain-Markdown Problem Radar file that lands in
/// <c>./output</c>. Markdown only: no HTML, so the file pastes cleanly into LinkedIn drafts, notes and proposals.
/// </summary>
public static class ProblemRadarWriter
{
    /// <summary>
    /// Writes the radar Markdown file, creating the output directory when it is missing.
    /// </summary>
    /// <param name="problems">The problems to write; they are written highest match score first.</param>
    /// <param name="outputPath">
    /// The full path of the Markdown file, for example
    /// <c>./output/problem_radar_BFSI_India_20261128.md</c>.
    /// </param>
    /// <param name="ct">Cancellation token for the file write.</param>
    /// <returns>A task that completes when the file is on disk.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="problems"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="outputPath"/> is null, empty, or whitespace.</exception>
    public static async Task WriteMarkdownAsync(List<ProblemItem> problems, string outputPath, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(problems);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ct.ThrowIfCancellationRequested();

        string markdown = BuildMarkdown(problems);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File
            .WriteAllTextAsync(outputPath, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Builds the Markdown text: one heading per problem with the five labelled bullets.
    /// </summary>
    /// <param name="problems">The problems to render; may be empty.</param>
    /// <returns>The complete Markdown document.</returns>
    private static string BuildMarkdown(List<ProblemItem> problems)
    {
        string industry = FirstValue(problems, problem => problem.Industry);
        string region = FirstValue(problems, problem => problem.Region);
        string date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var markdown = new StringBuilder();
        markdown.Append("# Problem Radar — ")
            .Append(industry)
            .Append(" / ")
            .Append(region)
            .Append(" — ")
            .AppendLine(date);
        markdown.AppendLine();

        if (problems.Count == 0)
        {
            markdown.AppendLine("_No problem passed the evidence check for this query._");
            markdown.AppendLine();
            return markdown.ToString();
        }

        markdown.Append(problems.Count)
            .AppendLine(" problem(s), highest match first. Every entry names its report and its data point.");
        markdown.AppendLine();

        IEnumerable<ProblemItem> ordered = problems
            .OrderByDescending(problem => problem.MatchScore)
            .ThenBy(problem => problem.Source, StringComparer.OrdinalIgnoreCase);

        foreach (ProblemItem problem in ordered)
        {
            markdown.Append("## ").AppendLine(OneLine(problem.Description));
            markdown.Append("- **Source:** ").AppendLine(OneLine(problem.Source));
            markdown.Append("- **Data point:** ").AppendLine(OneLine(problem.DataPoint));
            markdown.Append("- **Match score:** ").Append(problem.MatchScore).AppendLine("/100");
            markdown.Append("- **Why it matches me:** ").AppendLine(OneLine(problem.MatchRationale));
            markdown.Append("- **Suggested LinkedIn hook:** ").AppendLine(OneLine(problem.SuggestedHook));
            markdown.AppendLine();
        }

        return markdown.ToString();
    }

    /// <summary>
    /// Returns the first non-blank value of a field across the problems, so the title reflects the query even when
    /// the model repeated it inconsistently.
    /// </summary>
    /// <param name="problems">The problems to scan.</param>
    /// <param name="selector">The field to read.</param>
    /// <returns>The first usable value, or <c>Unknown</c> when the list is empty or the field is blank everywhere.</returns>
    private static string FirstValue(List<ProblemItem> problems, Func<ProblemItem, string> selector)
    {
        foreach (ProblemItem problem in problems)
        {
            string value = selector(problem).Trim();
            if (value.Length > 0)
            {
                return value;
            }
        }

        return "Unknown";
    }

    /// <summary>
    /// Collapses a value to a single line so it cannot break a Markdown heading or bullet.
    /// </summary>
    /// <param name="value">The text to flatten.</param>
    /// <returns>The single-line text, or <c>Not provided.</c> when the model left it blank.</returns>
    private static string OneLine(string value)
    {
        string flattened = value.ReplaceLineEndings(" ").Trim();
        return flattened.Length == 0 ? "Not provided." : flattened;
    }
}
