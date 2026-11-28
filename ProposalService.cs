namespace OpportunityHunter;

/// <summary>
/// Builds the three prompts the tool needs: hunt one opportunity, draft a proposal, and revise a draft.
/// </summary>
public sealed class ProposalService
{
    private const string ConsultantProfile =
        """
        Md. Akmal Hussain is an independent digital transformation consultant based in New Delhi, India,
        with more than 18 years of experience. His expertise covers TOGAF and enterprise architecture,
        cloud platforms (AWS and Azure), AI/ML solution design, the BFSI, retail and supply chain domains,
        and authoring responses to PSU (public sector undertaking) RFPs.
        """;

    /// <summary>
    /// Builds the prompt that asks DeepSeek for one realistic digital transformation opportunity brief.
    /// </summary>
    /// <param name="domains">
    /// The domains to favour, normally <see cref="AppConfig.Industries"/>. Ignored when null or empty.
    /// </param>
    /// <param name="region">The market to place the opportunity in. Defaults to <c>India</c> when blank.</param>
    /// <param name="jobSite">
    /// The job site that frames the brief, for example <c>GeM</c>. It is a label in the prompt only: the brief stays
    /// simulated and no portal is searched.
    /// </param>
    /// <returns>The prompt text.</returns>
    public string BuildOpportunityPrompt(
        IReadOnlyList<string>? domains = null,
        string? region = null,
        string? jobSite = null)
    {
        string targetRegion = string.IsNullOrWhiteSpace(region) ? "India" : region.Trim();

        var guidance = new List<string>();
        if (domains is { Count: > 0 })
        {
            guidance.Add($"Favour these domains, in this order: {string.Join(", ", domains)}.");
        }

        if (!string.IsNullOrWhiteSpace(jobSite))
        {
            guidance.Add(
                $"Frame it as an opportunity of the kind advertised on {jobSite.Trim()}, without inventing a " +
                "tender reference number, a portal URL or a publication date.");
        }

        string extraGuidance = guidance.Count == 0
            ? string.Empty
            : "Extra constraints: " + string.Join(" ", guidance) + Environment.NewLine;

        return $"""
            You are a bid analyst helping an independent consultant decide which opportunity to pursue.

            Consultant profile:
            {ConsultantProfile}

            Task: describe exactly ONE realistic digital transformation consulting opportunity in {targetRegion} that fits
            this profile. Make it specific: name the kind of client (for example a mid-sized private bank, a state
            PSU, a retail chain, or a logistics operator), state the business problem, and outline a plausible
            scope of work. Keep the whole answer under 250 words.

            {extraGuidance}Output rules:
            - Use exactly these five labels, in this order, each on its own line.
            - No preamble, no closing commentary, no markdown headings, no markdown bold, no bullets before labels.
            - Each of Client, Background, Budget Range and Deadline must be a single line.
            - Core Requirements may continue on extra lines, one requirement per line.
            - If a fact cannot be known, write [TO BE CONFIRMED] instead of inventing it.

            Client:
            Background:
            Core Requirements:
            Budget Range:
            Deadline:
            """;
    }

    /// <summary>
    /// Builds the proposal prompt that turns an opportunity brief into a structured JSON proposal document.
    /// </summary>
    /// <param name="opportunityText">The labelled opportunity brief.</param>
    /// <returns>The prompt text.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="opportunityText"/> is null, empty, or whitespace.</exception>
    public string BuildProposalPrompt(string opportunityText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(opportunityText);

        return $$"""
            You are drafting a consulting proposal for Md. Akmal Hussain, an independent digital transformation
            consultant based in New Delhi, India with 18+ years of experience across TOGAF, enterprise architecture,
            AWS/Azure cloud, AI/ML, BFSI/retail/supply chain, and PSU RFP authoring.

            Opportunity brief:
            ---
            {{opportunityText.Trim()}}
            ---

            Hard rules:
            1. Do not fabricate deliverables, prices, or timelines.
            2. Mark any uncertain item as [TO BE CONFIRMED].
            3. Set "pricing" and "terms" to exactly "[TO BE COMPLETED BY ME]".
            4. Tone: confident, plain, no hype words, no marketing fluff, no superlatives, no exclamation marks.
            5. Address the client's actual problem from the brief and reference only the capabilities that matter here.

            Output format:
            - Return exactly one JSON object and nothing else: no markdown, no code fences, no commentary.
            - Use exactly these keys, in this order, with these types:
            {
              "title": "string",
              "client": "string",
              "date": "string (ISO 8601 calendar date, for example 2026-01-31)",
              "executive_summary": "string",
              "our_approach": "string",
              "deliverables": ["string", "string"],
              "timeline": [{"phase": "string", "duration": "string"}],
              "pricing": "[TO BE COMPLETED BY ME]",
              "terms": "[TO BE COMPLETED BY ME]"
            }
            - "client" is the client named in the brief.
            - "deliverables" must contain at least two items, one deliverable per string.
            - "timeline" must contain at least two phases with realistic durations such as "2 weeks".
            - Do not add keys that are not listed above.
            """;
    }

    /// <summary>
    /// Builds the revision prompt that applies the consultant's feedback to the current JSON proposal.
    /// </summary>
    /// <param name="currentProposalJson">The proposal JSON the consultant is reviewing.</param>
    /// <param name="feedback">The consultant's free-text feedback.</param>
    /// <returns>The prompt text.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="currentProposalJson"/> or <paramref name="feedback"/> is null, empty, or whitespace.
    /// </exception>
    public string BuildRevisionPrompt(string currentProposalJson, string feedback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentProposalJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(feedback);

        return $$"""
            You are revising a consulting proposal for Md. Akmal Hussain. The consultant has reviewed the current
            proposal and given feedback. Apply that feedback precisely and return the complete updated proposal.

            Revision feedback from the consultant:
            ---
            {{feedback.Trim()}}
            ---

            Current proposal JSON:
            ---
            {{currentProposalJson.Trim()}}
            ---

            Rules:
            - Return the whole revised proposal as a single JSON object, not only the changed parts.
            - Keep exactly these keys and types: "title", "client", "date", "executive_summary", "our_approach",
              "deliverables" (array of strings), "timeline" (array of objects with "phase" and "duration"),
              "pricing", "terms".
            - Keep "pricing" and "terms" as [TO BE COMPLETED BY ME].
            - Do not fabricate deliverables, prices, or timelines; mark uncertain items as [TO BE CONFIRMED].
            - Tone: confident, plain, no hype words, no marketing fluff.
            - No markdown, no code fences, no commentary about the revision itself.
            """;
    }
}
