using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpportunityHunter;

/// <summary>
/// Finds business problems that real reports and surveys measured in a target industry and region, and rejects
/// anything the model cannot back with a named source and a specific number.
/// </summary>
public sealed class ProblemRadarService
{
    /// <summary>
    /// The search angles the service rotates through. Each run picks one so repeated runs do not return the same
    /// findings forever.
    /// </summary>
    private static readonly string[] SearchAngles =
    {
        "challenge",
        "barrier",
        "failure rate",
        "survey report",
        "adoption gap",
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private const string ConsultantProfile =
        """
        Md. Akmal Hussain is an independent digital transformation consultant based in New Delhi, India.
        - 18+ years in digital transformation and enterprise architecture, working with TOGAF.
        - Cloud platforms AWS and Azure; AI/ML strategy and hands-on implementation.
        - Industries served: BFSI, retail/QSR, supply chain, travel, PSU.
        - Serves India, UAE and KSA remotely.
        - Proof points: 30% FTE reduction through AI/ML, 30% infrastructure cost reduction,
          25% TCO reduction through application rationalization, 55% incident reduction.
        """;

    private readonly DeepSeekClient _deepSeekClient;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="deepSeekClient">The client used to send the research prompt.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="deepSeekClient"/> is null.</exception>
    public ProblemRadarService(DeepSeekClient deepSeekClient)
    {
        ArgumentNullException.ThrowIfNull(deepSeekClient);
        _deepSeekClient = deepSeekClient;
    }

    /// <summary>
    /// Asks DeepSeek for evidence-backed problems in one industry and region, then keeps only the entries that
    /// carry both a data point and a source with a year in it.
    /// </summary>
    /// <param name="industry">The target industry, for example <c>BFSI</c>.</param>
    /// <param name="region">The target market, for example <c>India</c>, <c>UAE</c> or <c>KSA</c>.</param>
    /// <param name="ct">Cancellation token for the HTTP call.</param>
    /// <returns>
    /// The verified problems, highest match score first. An empty list means the reply could not be parsed or
    /// nothing passed the evidence check; a warning is printed in both cases.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="industry"/> or <paramref name="region"/> is null, empty, or whitespace.
    /// </exception>
    public async Task<List<ProblemItem>> FindProblemsAsync(
        string industry,
        string region,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(industry);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);

        string industryText = industry.Trim();
        string regionText = region.Trim();
        string searchQuery = BuildSearchQuery(industryText, regionText);

        string reply = await _deepSeekClient
            .ChatAsync(BuildPrompt(searchQuery, industryText, regionText), ct)
            .ConfigureAwait(false);

        List<ProblemItem>? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<List<ProblemItem>>(ExtractJsonArray(reply), ReadOptions);
        }
        catch (JsonException ex)
        {
            WriteWarning($"DeepSeek did not return a usable JSON array ({ex.Message}); no problems were collected.");
            return new List<ProblemItem>();
        }

        if (parsed is null)
        {
            WriteWarning("DeepSeek returned the JSON literal 'null' instead of an array; no problems were collected.");
            return new List<ProblemItem>();
        }

        var verified = new List<ProblemItem>();
        int dropped = 0;

        foreach (ProblemItem item in parsed)
        {
            // No data point, or a source with no year in it, means the finding cannot be checked: drop it.
            if (string.IsNullOrWhiteSpace(item.Description)
                || string.IsNullOrWhiteSpace(item.DataPoint)
                || !item.Source.Any(char.IsDigit))
            {
                dropped++;
                continue;
            }

            string itemIndustry = item.Industry.Trim();
            string itemRegion = item.Region.Trim();

            verified.Add(item with
            {
                Description = item.Description.Trim(),
                Source = item.Source.Trim(),
                DataPoint = item.DataPoint.Trim(),
                Industry = itemIndustry.Length > 0 ? itemIndustry : industryText,
                Region = itemRegion.Length > 0 ? itemRegion : regionText,
                MatchRationale = item.MatchRationale.Trim(),
                MatchScore = Math.Clamp(item.MatchScore, 0, 100),
                SuggestedHook = item.SuggestedHook.Trim(),
            });
        }

        verified.Sort((left, right) => right.MatchScore.CompareTo(left.MatchScore));

        if (dropped > 0)
        {
            WriteWarning(
                $"Dropped {dropped} problem(s) with no data point, no description, or a source that carries no year.");
        }

        return verified;
    }

    /// <summary>
    /// Combines the industry, the region and one rotated search angle into the query the prompt asks the model to
    /// research.
    /// </summary>
    /// <param name="industry">The trimmed target industry.</param>
    /// <param name="region">The trimmed target region.</param>
    /// <returns>A query such as <c>BFSI India digital transformation adoption gap</c>.</returns>
    private static string BuildSearchQuery(string industry, string region)
    {
        string angle = SearchAngles[Random.Shared.Next(SearchAngles.Length)];
        return $"{industry} {region} digital transformation {angle}";
    }

    /// <summary>
    /// Builds the research-analyst prompt, including the anti-fabrication rules, the consultant profile used for
    /// scoring, and the exact JSON shape requested back.
    /// </summary>
    /// <param name="searchQuery">The combined query line.</param>
    /// <param name="industry">The trimmed target industry.</param>
    /// <param name="region">The trimmed target region.</param>
    /// <returns>The prompt text.</returns>
    private static string BuildPrompt(string searchQuery, string industry, string region)
    {
        return $$"""
            You are a research analyst who finds published evidence of business problems. You are not a copywriter.

            The reader of your output is this consultant:
            {{ConsultantProfile}}

            Search query: {{searchQuery}}
            Target industry: {{industry}}
            Target region: {{region}}

            Task: extract 3 to 6 real business problems in the target industry and region that this consultant can
            solve, and that he could cite in LinkedIn posts, client conversations and proposal backgrounds.

            Hard rules:
            1. Only extract problems that appear in real, named reports or surveys: a vendor's annual report, a
               regulator or ministry publication, an industry body survey, or a named consultancy study.
            2. Every problem must cite the report name with its year AND one specific number: a percentage, a
               survey sample size, or the report year.
            3. If you cannot recall a real data point for a problem, do NOT include that problem.
            4. Do NOT invent report names, publishers, sample sizes or statistics. A wrong citation is worse than a
               missing problem, and every entry is checked before it reaches the report.
            5. "match_score" must be an integer from 0 to 100 for how directly the problem fits the consultant's
               TOGAF, enterprise architecture, AWS/Azure, AI/ML, application rationalization and cost/incident
               reduction experience.
            6. "suggested_hook" is one sentence that opens with a specific scenario or number. Never open with
               "In today's rapidly evolving", "In the ever-changing", "As we all know" or any similar cliche.

            Output format:
            - Return a raw JSON array only: no markdown, no code fences, no commentary, no text before or after it.
            - Use exactly these keys in every element, in this order:
            [
              {
                "description": "string",
                "source": "string (report name + year)",
                "data_point": "string (specific number)",
                "industry": "string",
                "region": "string",
                "match_rationale": "string (tie to TOGAF/cloud/AI/ML/app rationalization experience)",
                "match_score": 0-100,
                "suggested_hook": "string (one-line LinkedIn opening, specific scenario or number, no 'in today's rapidly evolving' cliches)"
              }
            ]
            """;
    }

    /// <summary>
    /// Removes markdown code fences and any surrounding commentary, leaving the outermost JSON array.
    /// </summary>
    /// <param name="reply">The raw assistant reply.</param>
    /// <returns>The JSON array text.</returns>
    private static string ExtractJsonArray(string reply)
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

        int start = trimmed.IndexOf('[');
        int end = trimmed.LastIndexOf(']');
        return start >= 0 && end > start ? trimmed[start..(end + 1)] : trimmed;
    }

    /// <summary>
    /// Prints a warning block to standard error, matching the rest of the tool.
    /// </summary>
    /// <param name="message">The warning text.</param>
    private static void WriteWarning(string message)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine($"[warning] {message}");
        Console.Error.WriteLine();
    }
}
