using System.Globalization;
using System.Text;

namespace OpportunityHunter;

/// <summary>
/// Console entry point. Orchestration only: configuration, the module menu, the Problem Radar, and the
/// opportunity, proposal, review, document and email workflow that ends with an explicit "ok".
/// </summary>
internal static class Program
{
    private const string ProposalSubject = "Digital Transformation Consulting Proposal";
    private const string ReviewPrompt =
        "Type 'ok' to send, 'quit' to exit, 'to <email>' to change the recipient, or type revision feedback:";

    private const string ProblemRadarChoice = "1";
    private const string ProposalChoice = "2";

    /// <summary>
    /// Loads the configuration, shows the module menu, and runs the module the user picks.
    /// </summary>
    /// <param name="args">
    /// Passed to the proposal flow: an optional recipient, either <c>--to address@example.com</c>,
    /// <c>--to=address@example.com</c>, or a bare <c>address@example.com</c>.
    /// </param>
    /// <returns>0 on success or a clean exit; 1 when configuration or the chosen module fails.</returns>
    private static async Task<int> Main(string[] args)
    {
        Console.WriteLine("OpportunityHunter");
        Console.WriteLine("Problem Radar for content, plus one opportunity, one proposal, sent only after your explicit 'ok'.");
        Console.WriteLine();

        AppConfig config;
        try
        {
            config = AppConfig.Load();
        }
        catch (InvalidOperationException ex)
        {
            WriteError("Configuration problem", ex);
            return 1;
        }

        Console.WriteLine("Configuration loaded.");
        Console.WriteLine();

        string? module = PromptForModule();
        if (module is null)
        {
            Console.WriteLine("Exiting.");
            return 0;
        }

        Console.WriteLine();
        using var deepSeekClient = new DeepSeekClient(config.DeepSeekApiKey);

        return module == ProblemRadarChoice
            ? await RunProblemRadarAsync(deepSeekClient, config)
            : await RunProposalFlowAsync(deepSeekClient, config, args);
    }

    /// <summary>
    /// Runs the hunt, draft, review and send workflow. Nothing is emailed until the human types "ok".
    /// </summary>
    /// <param name="deepSeekClient">The client used for the opportunity and proposal prompts.</param>
    /// <param name="config">The loaded configuration, used for the Gmail sender and the default recipient.</param>
    /// <param name="args">
    /// Optional recipient: either <c>--to address@example.com</c>, <c>--to=address@example.com</c>, or a bare
    /// <c>address@example.com</c>. With no argument the recipient comes from <c>appsettings.json</c>, and if that
    /// is empty the app prompts for it.
    /// </param>
    /// <returns>
    /// 0 when the email was sent or the user exited; 1 when the recipient, a DeepSeek call, or the email send fails.
    /// </returns>
    private static async Task<int> RunProposalFlowAsync(DeepSeekClient deepSeekClient, AppConfig config, string[] args)
    {
        // The recipient is per run: --to / positional argument, then appsettings.json, then a prompt.
        string recipient;
        if (TryReadRecipientArguments(args, out string? argumentRecipient, out string? argumentProblem))
        {
            if (argumentProblem is not null)
            {
                Console.Error.WriteLine();
                Console.Error.WriteLine($"[error] {argumentProblem}");
                Console.Error.WriteLine("Usage: dotnet run -- [--to <email>]");
                Console.Error.WriteLine();
                return 1;
            }

            recipient = argumentRecipient!;
            Console.WriteLine($"Recipient: {recipient} (from command line)");
        }
        else if (config.ClientEmail.Length > 0)
        {
            recipient = config.ClientEmail;
            Console.WriteLine($"Recipient: {recipient} (from {AppConfig.SettingsFileName})");
        }
        else
        {
            string? typedRecipient = PromptForRecipient();
            if (typedRecipient is null)
            {
                Console.WriteLine();
                Console.WriteLine("Exiting without sending.");
                return 0;
            }

            recipient = typedRecipient;
            Console.WriteLine($"Recipient: {recipient}");
        }

        Console.WriteLine();

        var proposalService = new ProposalService();

        // The lists in appsettings.json drive the prompt, so editing the configuration changes what the agent
        // hunts for: the first region is the home market, and one job site is sampled per run.
        string homeMarket = config.Regions[0];
        string jobSite = config.JobSites[Random.Shared.Next(config.JobSites.Length)];
        Console.WriteLine($"Job site: {jobSite} (simulated brief: no live search yet)");
        Console.WriteLine($"Market: {homeMarket}");
        Console.WriteLine($"Domains: {string.Join(", ", config.Industries)}");
        Console.WriteLine();

        // Step 2: hunt one opportunity.
        string opportunityBrief;
        try
        {
            opportunityBrief = await deepSeekClient.ChatAsync(
                proposalService.BuildOpportunityPrompt(config.Industries, homeMarket, jobSite));
        }
        catch (Exception ex)
        {
            WriteError("Could not get an opportunity from DeepSeek", ex);
            return 1;
        }

        // TODO: replace this simulated opportunity with a real GeM/CPPP search tool
        // in a later version. Today the brief is generated by the model and is not
        // verified against any tender portal, so treat it as a realistic simulation.
        Console.WriteLine("=== OPPORTUNITY ===");
        Console.WriteLine();
        try
        {
            Opportunity opportunity = Opportunity.Parse(opportunityBrief);
            opportunityBrief = opportunity.ToBrief();
            Console.WriteLine(opportunityBrief);
        }
        catch (FormatException)
        {
            Console.WriteLine("[warning] DeepSeek did not use the expected labels; showing the raw output instead.");
            Console.WriteLine();
            Console.WriteLine(opportunityBrief);
        }

        Console.WriteLine();
        Console.WriteLine("Drafting a proposal...");
        Console.WriteLine();

        // Step 3: draft the proposal as structured JSON.
        string proposalJson;
        try
        {
            proposalJson = await deepSeekClient.ChatAsync(proposalService.BuildProposalPrompt(opportunityBrief));
        }
        catch (Exception ex)
        {
            WriteError("Could not draft a proposal", ex);
            return 1;
        }

        ProposalDocument proposal;
        try
        {
            proposal = ProposalDocument.Parse(proposalJson);
        }
        catch (InvalidOperationException ex)
        {
            WriteError("DeepSeek did not return a usable proposal JSON", ex);
            return 1;
        }

        PrintProposal("=== PROPOSAL DRAFT ===", proposal);

        // Step 4: human review loop. The proposal leaves this loop only through an explicit "ok".
        while (true)
        {
            Console.WriteLine(ReviewPrompt);
            string? input = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(input))
            {
                continue;
            }

            string command = input.Trim();

            if (command.Equals("quit", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine();
                Console.WriteLine("Exiting without sending.");
                return 0;
            }

            if (TryParseRecipientCommand(command, out string newRecipient))
            {
                Console.WriteLine();

                if (newRecipient.Length == 0)
                {
                    Console.WriteLine("[warning] Use 'to <email>' to set the recipient, for example: to priya@acme.com");
                }
                else if (!AppConfig.IsValidEmail(newRecipient, out string recipientProblem))
                {
                    Console.WriteLine($"[warning] {recipientProblem}");
                }
                else
                {
                    recipient = newRecipient;
                    Console.WriteLine($"Recipient changed to {recipient}.");
                }

                Console.WriteLine();
                continue;
            }

            if (command.Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            ProposalDocument revisedProposal;
            try
            {
                string revisedJson = await deepSeekClient.ChatAsync(
                    proposalService.BuildRevisionPrompt(proposal.ToJson(), command));
                revisedProposal = ProposalDocument.Parse(revisedJson);
            }
            catch (Exception ex)
            {
                WriteError("Revision request failed; the current proposal is unchanged", ex);
                Console.WriteLine();
                continue;
            }

            proposal = revisedProposal;
            PrintProposal("=== REVISED PROPOSAL ===", proposal);
        }

        // Step 5: generate the documents, then send them. A document failure never blocks the send.
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string outputDirectory = Path.Combine(Directory.GetCurrentDirectory(), "output");
        string docxPath = Path.Combine(outputDirectory, $"proposal_{timestamp}.docx");
        string pptxPath = Path.Combine(outputDirectory, $"proposal_{timestamp}.pptx");

        var documentService = new DocumentService();
        var attachments = new List<string>();

        Console.WriteLine("Generating documents...");
        Console.WriteLine();

        try
        {
            Directory.CreateDirectory(outputDirectory);
        }
        catch (Exception ex)
        {
            WriteError($"Could not create {outputDirectory}", ex);
        }

        try
        {
            await documentService.GenerateDocxAsync(proposal, docxPath);
            Console.WriteLine($"DOCX: {docxPath}");
            attachments.Add(docxPath);
        }
        catch (Exception ex)
        {
            WriteError("DOCX generation failed; continuing without it", ex);
        }

        try
        {
            await documentService.GeneratePptxAsync(proposal, pptxPath);
            Console.WriteLine($"PPTX: {pptxPath}");
            attachments.Add(pptxPath);
        }
        catch (Exception ex)
        {
            WriteError("PPTX generation failed; continuing without it", ex);
        }

        if (attachments.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("[warning] No documents were generated; the email will carry the proposal text only.");
        }

        // Step 6: send, and only because the human typed "ok".
        string subject = string.IsNullOrWhiteSpace(proposal.Title) ? ProposalSubject : proposal.Title.Trim();
        var emailService = new EmailService(config.GmailAddress, config.GmailAppPassword);
        try
        {
            await emailService.SendAsync(
                recipient,
                subject,
                proposal.ToEmailBody(attachments.Count > 0),
                attachments);
            Console.WriteLine();
            Console.WriteLine($"Email sent to {recipient} with {attachments.Count} attachment(s).");
            return 0;
        }
        catch (Exception ex)
        {
            WriteError($"Email was NOT sent to {recipient}", ex);
            return 1;
        }
    }

    /// <summary>
    /// Prints the verified problems, highest match score first, in a form that is easy to read in a terminal.
    /// </summary>
    /// <param name="industry">The industry the user asked for.</param>
    /// <param name="region">The region the user asked for.</param>
    /// <param name="problems">The verified problems to print.</param>
    private static void PrintProblems(string industry, string region, List<ProblemItem> problems)
    {
        Console.WriteLine($"=== PROBLEM RADAR — {industry} / {region} ===");
        Console.WriteLine();

        int number = 1;
        foreach (ProblemItem problem in problems.OrderByDescending(item => item.MatchScore))
        {
            Console.WriteLine($"{number++}. [{problem.MatchScore}/100] {problem.Description}");
            Console.WriteLine($"   Source: {problem.Source}");
            Console.WriteLine($"   Data point: {problem.DataPoint}");
            Console.WriteLine($"   Why it matches me: {problem.MatchRationale}");
            Console.WriteLine($"   Hook: {problem.SuggestedHook}");
            Console.WriteLine();
        }
    }

    /// <summary>
    /// Turns an industry or region into a file-name-safe fragment, for example <c>Retail/QSR</c> into
    /// <c>Retail-QSR</c>.
    /// </summary>
    /// <param name="value">The raw label.</param>
    /// <returns>The label with every non-alphanumeric character replaced by a single hyphen.</returns>
    private static string SanitizeFileNamePart(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (char character in value.Trim())
        {
            builder.Append(char.IsLetterOrDigit(character) ? character : '-');
        }

        string cleaned = builder.ToString().Trim('-');

        while (cleaned.Contains("--", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("--", "-", StringComparison.Ordinal);
        }

        return cleaned.Length == 0 ? "unknown" : cleaned;
    }

    /// <summary>
    /// Runs the Problem Radar: asks for an industry and region from the configured lists, searches DeepSeek for
    /// evidence-backed problems, prints them, and writes the Markdown file into <c>./output</c>.
    /// </summary>
    /// <param name="deepSeekClient">The client used for the research prompt.</param>
    /// <param name="config">
    /// The loaded configuration; <see cref="AppConfig.Industries"/> and <see cref="AppConfig.Regions"/> become the
    /// numbered menu options.
    /// </param>
    /// <returns>
    /// 0 when the Markdown file was written; 1 when the search failed or nothing verifiable came back.
    /// </returns>
    private static async Task<int> RunProblemRadarAsync(DeepSeekClient deepSeekClient, AppConfig config)
    {
        string? industry = PromptForChoice("Industry", config.Industries);
        if (industry is null)
        {
            Console.WriteLine("Exiting.");
            return 0;
        }

        string? region = PromptForChoice("Region", config.Regions);
        if (region is null)
        {
            Console.WriteLine("Exiting.");
            return 0;
        }

        Console.WriteLine();
        Console.WriteLine($"Searching for published problems in {industry} / {region}...");
        Console.WriteLine();

        var radarService = new ProblemRadarService(deepSeekClient);

        List<ProblemItem> problems;
        try
        {
            problems = await radarService.FindProblemsAsync(industry, region);
        }
        catch (Exception ex)
        {
            WriteError("Problem Radar search failed", ex);
            return 1;
        }

        if (problems.Count == 0)
        {
            Console.WriteLine(
                "[warning] No problem with a named source and a real data point came back, so nothing was written.");
            Console.WriteLine("Re-run to sample a different search angle, or try another industry or region.");
            Console.WriteLine();
            return 1;
        }

        PrintProblems(industry, region, problems);

        string date = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string outputPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            "output",
            $"problem_radar_{SanitizeFileNamePart(industry)}_{SanitizeFileNamePart(region)}_{date}.md");

        try
        {
            await ProblemRadarWriter.WriteMarkdownAsync(problems, outputPath, CancellationToken.None);
        }
        catch (Exception ex)
        {
            WriteError($"Could not write {outputPath}", ex);
            return 1;
        }

        Console.WriteLine($"Problem radar written to {outputPath}");
        Console.WriteLine();
        return 0;
    }

    /// <summary>
    /// Shows the startup menu and returns the chosen module.
    /// </summary>
    /// <returns>
    /// <c>1</c> for the Problem Radar, <c>2</c> for the proposal flow, or <see langword="null"/> when the user
    /// exits or standard input ends.
    /// </returns>
    private static string? PromptForModule()
    {
        Console.WriteLine("What do you want to do?");
        Console.WriteLine($"  {ProblemRadarChoice}) Problem Radar: find data-backed problems for content and proposals");
        Console.WriteLine($"  {ProposalChoice}) Hunt an opportunity and draft a proposal");
        Console.WriteLine("  3) Exit");
        Console.WriteLine();

        while (true)
        {
            Console.Write($"Choose {ProblemRadarChoice}, {ProposalChoice} or 3 [{ProblemRadarChoice}]: ");
            string? input = Console.ReadLine();

            if (input is null)
            {
                Console.WriteLine();
                return null;
            }

            string choice = input.Trim();

            if (choice.Length == 0)
            {
                return ProblemRadarChoice;
            }

            if (choice == ProblemRadarChoice || choice == ProposalChoice)
            {
                return choice;
            }

            if (choice == "3"
                || choice.Equals("quit", StringComparison.OrdinalIgnoreCase)
                || choice.Equals("exit", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            Console.WriteLine($"[warning] Type {ProblemRadarChoice}, {ProposalChoice} or 3.");
        }
    }

    /// <summary>
    /// Asks for an industry or region, offering the usual choices and accepting free text.
    /// </summary>
    /// <param name="label">The prompt label, for example <c>Industry</c>.</param>
    /// <param name="options">The numbered defaults; the first one is used when the user just presses Enter.</param>
    /// <returns>The chosen value, or <see langword="null"/> when the user quits or standard input ends.</returns>
    private static string? PromptForChoice(string label, IReadOnlyList<string> options)
    {
        Console.WriteLine($"{label}:");
        for (int index = 0; index < options.Count; index++)
        {
            Console.WriteLine($"  {index + 1}) {options[index]}");
        }

        while (true)
        {
            Console.Write($"{label} [1]: ");
            string? input = Console.ReadLine();

            if (input is null || input.Trim().Equals("quit", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string value = input.Trim();

            if (value.Length == 0)
            {
                return options[0];
            }

            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int selected)
                && selected >= 1
                && selected <= options.Count)
            {
                return options[selected - 1];
            }

            if (value.Length >= 2)
            {
                return value;
            }

            Console.WriteLine($"[warning] Type a number from 1 to {options.Count}, or the name you want.");
        }
    }

    /// <summary>
    /// Prints a parsed proposal in readable form between a header and a blank line.
    /// </summary>
    /// <param name="header">The banner line, for example <c>=== PROPOSAL DRAFT ===</c>.</param>
    /// <param name="proposal">The proposal to print.</param>
    private static void PrintProposal(string header, ProposalDocument proposal)
    {
        Console.WriteLine(header);
        Console.WriteLine();
        Console.WriteLine(proposal.ToPlainText());
        Console.WriteLine();
    }

    /// <summary>
    /// Prints a readable error block including the full exception message.
    /// </summary>
    /// <param name="headline">What failed, in plain language.</param>
    /// <param name="exception">The exception that caused the failure.</param>
    private static void WriteError(string headline, Exception exception)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine($"[error] {headline}: {exception.Message}");
        Console.Error.WriteLine();
    }

    /// <summary>
    /// Reads an optional recipient from the command line, accepting <c>--to x@y.com</c>, <c>--to=x@y.com</c> or
    /// a bare <c>x@y.com</c>.
    /// </summary>
    /// <param name="args">The raw command-line arguments.</param>
    /// <param name="recipient">Receives the trimmed, validated address when one was supplied.</param>
    /// <param name="problem">Receives a usage problem when the arguments are malformed.</param>
    /// <returns><see langword="true"/> when a recipient was supplied, even if it turned out to be invalid.</returns>
    private static bool TryReadRecipientArguments(string[] args, out string? recipient, out string? problem)
    {
        recipient = null;
        problem = null;

        for (int index = 0; index < args.Length; index++)
        {
            string current = args[index];

            if (current.Equals("--to", StringComparison.OrdinalIgnoreCase))
            {
                if (index + 1 >= args.Length)
                {
                    problem = "The --to option needs an email address after it.";
                    return true;
                }

                recipient = args[++index];
                continue;
            }

            if (current.StartsWith("--to=", StringComparison.OrdinalIgnoreCase))
            {
                recipient = current["--to=".Length..];
                continue;
            }

            if (current.StartsWith("--", StringComparison.Ordinal))
            {
                problem = $"Unknown option '{current}'. The only option is --to <email>.";
                return true;
            }

            if (recipient is not null)
            {
                problem = $"Only one recipient can be given, but both '{recipient}' and '{current}' were supplied.";
                return true;
            }

            recipient = current;
        }

        if (recipient is null)
        {
            return false;
        }

        if (!AppConfig.IsValidEmail(recipient, out string emailProblem))
        {
            problem = emailProblem;
            return true;
        }

        recipient = recipient.Trim();
        return true;
    }

    /// <summary>
    /// Asks for the recipient at startup when neither the command line nor <c>appsettings.json</c> provides one.
    /// </summary>
    /// <returns>The validated address, or <see langword="null"/> when the user types <c>quit</c>.</returns>
    private static string? PromptForRecipient()
    {
        Console.WriteLine();
        Console.WriteLine("{0} has no ClientEmail, so the recipient is asked for each run.", AppConfig.SettingsFileName);
        Console.WriteLine("Type the client email for this proposal, or 'quit' to exit:");

        while (true)
        {
            Console.Write("> ");
            string? input = Console.ReadLine();

            if (input is null || input.Trim().Equals("quit", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string candidate = input.Trim();

            if (candidate.Length == 0)
            {
                continue;
            }

            if (!AppConfig.IsValidEmail(candidate, out string problem))
            {
                Console.WriteLine($"[warning] {problem}");
                continue;
            }

            return candidate;
        }
    }

    /// <summary>
    /// Recognises the review-loop command <c>to &lt;email&gt;</c> without swallowing ordinary feedback. Text such
    /// as <c>to make it shorter</c> has no <c>@</c>, so it stays revision feedback.
    /// </summary>
    /// <param name="command">The trimmed review-loop input.</param>
    /// <param name="recipient">Receives the new address, or an empty string when the email part is missing.</param>
    /// <returns><see langword="true"/> when the input is a recipient command.</returns>
    private static bool TryParseRecipientCommand(string command, out string recipient)
    {
        recipient = string.Empty;

        if (!command.StartsWith("to", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (command.Length == 2)
        {
            return true;
        }

        if (!char.IsWhiteSpace(command[2]))
        {
            return false;
        }

        string remainder = command[2..].Trim();

        if (remainder.Length == 0)
        {
            return true;
        }

        if (!remainder.Contains('@', StringComparison.Ordinal))
        {
            return false;
        }

        recipient = remainder;
        return true;
    }
}
