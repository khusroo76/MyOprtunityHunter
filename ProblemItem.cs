using System.Text.Json.Serialization;

namespace OpportunityHunter;

/// <summary>
/// One business problem that a named report or survey actually measured, together with the reason it matches
/// Md. Akmal Hussain's background and an angle for a LinkedIn post. Every field is filled by
/// <see cref="ProblemRadarService"/> from the model's reply, and nothing reaches a report without a source and a
/// data point.
/// </summary>
public sealed record ProblemItem
{
    /// <summary>Gets the problem statement in one or two plain sentences.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets the report or survey name with its year, for example "Flexera 2025 State of the Cloud Report".</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Gets the specific figure that proves the problem, for example "29% of IaaS/PaaS spend is wasted".</summary>
    [JsonPropertyName("data_point")]
    public string DataPoint { get; init; } = string.Empty;

    /// <summary>Gets the industry the problem was measured in.</summary>
    [JsonPropertyName("industry")]
    public string Industry { get; init; } = string.Empty;

    /// <summary>Gets the market or region the problem was measured in.</summary>
    [JsonPropertyName("region")]
    public string Region { get; init; } = string.Empty;

    /// <summary>
    /// Gets the reason this problem matches the consultant's TOGAF, cloud, AI/ML and application rationalization
    /// experience.
    /// </summary>
    [JsonPropertyName("match_rationale")]
    public string MatchRationale { get; init; } = string.Empty;

    /// <summary>Gets the relevance score from 0 to 100, where 100 is a perfect fit for the consultant's background.</summary>
    [JsonPropertyName("match_score")]
    public int MatchScore { get; init; }

    /// <summary>Gets a one-line LinkedIn opening that leads with a scenario or a number, not a cliche.</summary>
    [JsonPropertyName("suggested_hook")]
    public string SuggestedHook { get; init; } = string.Empty;
}
