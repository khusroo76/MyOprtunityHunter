using Microsoft.Extensions.Configuration;

namespace OpportunityHunter;

/// <summary>
/// Strongly typed application configuration, loaded from <c>appsettings.json</c> in the current directory.
/// </summary>
public sealed record AppConfig
{
    /// <summary>Name of the local configuration file that holds the real secrets (never committed).</summary>
    public const string SettingsFileName = "appsettings.json";

    /// <summary>Placeholder value shipped in <c>appsettings.example.json</c> for the DeepSeek key.</summary>
    public const string DeepSeekApiKeyPlaceholder = "sk-your-key-here";

    /// <summary>Placeholder value shipped in <c>appsettings.example.json</c> for the Gmail address.</summary>
    public const string GmailAddressPlaceholder = "your-email@gmail.com";

    /// <summary>Placeholder value shipped in <c>appsettings.example.json</c> for the Gmail app password.</summary>
    public const string GmailAppPasswordPlaceholder = "your-16-char-app-password";

    /// <summary>Placeholder value shipped in <c>appsettings.example.json</c> for the client address.</summary>
    public const string ClientEmailPlaceholder = "client@example.com";

    /// <summary>Gets the DeepSeek API key used for chat completion calls.</summary>
    public required string DeepSeekApiKey { get; init; }

    /// <summary>Gets the Gmail address that authenticates to SMTP and appears as the sender.</summary>
    public required string GmailAddress { get; init; }

    /// <summary>Gets the 16-character Gmail app password (spaces removed) used for SMTP authentication.</summary>
    public required string GmailAppPassword { get; init; }

    /// <summary>
    /// Gets the default recipient address, or an empty string when no default is configured and the recipient is
    /// supplied per run with <c>--to</c>, a positional argument, or the interactive prompt.
    /// </summary>
    public string ClientEmail { get; init; } = string.Empty;

    /// <summary>
    /// Loads <c>appsettings.json</c> from the current directory and validates every required value.
    /// </summary>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the file is missing, unreadable, or any required value is absent, blank, or still the example placeholder.
    /// </exception>
    public static AppConfig Load()
    {
        string basePath = Directory.GetCurrentDirectory();
        string settingsPath = Path.Combine(basePath, SettingsFileName);

        if (!File.Exists(settingsPath))
        {
            throw new InvalidOperationException(
                $"Configuration file '{SettingsFileName}' was not found in '{basePath}'. " +
                $"Create it by copying appsettings.example.json to {SettingsFileName} and filling in your real values.");
        }

        IConfigurationRoot configuration;
        try
        {
            configuration = new ConfigurationBuilder()
                .SetBasePath(basePath)
                .AddJsonFile(SettingsFileName, optional: false, reloadOnChange: false)
                .Build();
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or IOException)
        {
            throw new InvalidOperationException(
                $"Configuration file '{settingsPath}' could not be read: {ex.Message}", ex);
        }

        var problems = new List<string>();

        string deepSeekApiKey = ReadRequired(configuration, nameof(DeepSeekApiKey), DeepSeekApiKeyPlaceholder, problems);
        string gmailAddress = ReadRequired(configuration, nameof(GmailAddress), GmailAddressPlaceholder, problems);
        string gmailAppPassword = ReadRequired(configuration, nameof(GmailAppPassword), GmailAppPasswordPlaceholder, problems);
        string clientEmail = ReadOptional(configuration, nameof(ClientEmail), ClientEmailPlaceholder);

        if (gmailAppPassword.Length > 0)
        {
            string compactPassword = gmailAppPassword.Replace(" ", string.Empty, StringComparison.Ordinal);
            if (compactPassword.Length != 16)
            {
                problems.Add(
                    $"'{nameof(GmailAppPassword)}' must be the 16-character Google app password " +
                    $"(found {compactPassword.Length} characters after removing spaces). " +
                    "Generate one at https://myaccount.google.com/apppasswords.");
            }

            gmailAppPassword = compactPassword;
        }

        if (gmailAddress.Length > 0 && !gmailAddress.Contains('@', StringComparison.Ordinal))
        {
            problems.Add($"'{nameof(GmailAddress)}' does not look like an email address ('{gmailAddress}').");
        }

        if (clientEmail.Length > 0 && !IsValidEmail(clientEmail, out string clientEmailProblem))
        {
            problems.Add($"'{nameof(ClientEmail)}': {clientEmailProblem}");
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"'{settingsPath}' is not usable yet:{Environment.NewLine}" +
                string.Join(Environment.NewLine, problems.Select(problem => "  - " + problem)) +
                Environment.NewLine +
                "See README.md for the setup steps.");
        }

        return new AppConfig
        {
            DeepSeekApiKey = deepSeekApiKey,
            GmailAddress = gmailAddress,
            GmailAppPassword = gmailAppPassword,
            ClientEmail = clientEmail,
        };
    }

    /// <summary>
    /// Reads a required value, recording a human-readable problem when it is blank or still a placeholder.
    /// </summary>
    /// <param name="configuration">The loaded configuration root.</param>
    /// <param name="key">The configuration key to read.</param>
    /// <param name="placeholder">The example placeholder value for that key.</param>
    /// <param name="problems">Collects validation problems for a single consolidated error message.</param>
    /// <returns>The trimmed value, or an empty string when the value is unusable.</returns>
    private static string ReadRequired(IConfiguration configuration, string key, string placeholder, List<string> problems)
    {
        string? value = configuration[key];

        if (string.IsNullOrWhiteSpace(value))
        {
            problems.Add($"'{key}' is missing or empty.");
            return string.Empty;
        }

        value = value.Trim();

        if (IsPlaceholder(value, placeholder))
        {
            problems.Add($"'{key}' still contains the example placeholder value ('{value}'). Put your real value in {SettingsFileName}.");
            return string.Empty;
        }

        return value;
    }

    /// <summary>
    /// Reads an optional value. A blank value, or the example placeholder, is treated as "not set" instead of a
    /// problem, so the app can ask for it at runtime.
    /// </summary>
    /// <param name="configuration">The loaded configuration root.</param>
    /// <param name="key">The configuration key to read.</param>
    /// <param name="placeholder">The example placeholder value for that key.</param>
    /// <returns>The trimmed value, or an empty string when it is absent, blank or still an example.</returns>
    private static string ReadOptional(IConfiguration configuration, string key, string placeholder)
    {
        string? value = configuration[key];

        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        value = value.Trim();

        return IsPlaceholder(value, placeholder) ? string.Empty : value;
    }

    /// <summary>
    /// Checks whether a string is usable as a recipient address for this app. This is deliberately a plain
    /// sanity check (one <c>@</c>, a dotted domain, no separators), not full RFC 5322 validation.
    /// </summary>
    /// <param name="value">The candidate address, possibly null.</param>
    /// <param name="problem">Receives a human-readable explanation when the address is unusable.</param>
    /// <returns><see langword="true"/> when the address looks usable.</returns>
    public static bool IsValidEmail(string? value, out string problem)
    {
        problem = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            problem = "The address is empty.";
            return false;
        }

        string candidate = value.Trim();

        if (candidate.Length < 5 || candidate.Length > 254)
        {
            problem = $"'{candidate}' is not a plausible email address (length {candidate.Length}).";
            return false;
        }

        if (candidate.Any(char.IsWhiteSpace)
            || candidate.Contains(',', StringComparison.Ordinal)
            || candidate.Contains(';', StringComparison.Ordinal)
            || candidate.Contains('"', StringComparison.Ordinal))
        {
            problem = $"'{candidate}' must not contain spaces, commas, semicolons or quotes.";
            return false;
        }

        int atIndex = candidate.IndexOf('@', StringComparison.Ordinal);
        if (atIndex <= 0 || atIndex != candidate.LastIndexOf('@'))
        {
            problem = $"'{candidate}' must contain exactly one '@' with something before it.";
            return false;
        }

        string domain = candidate[(atIndex + 1)..];
        if (domain.Length < 3
            || domain.StartsWith(".", StringComparison.Ordinal)
            || domain.EndsWith(".", StringComparison.Ordinal)
            || domain.Contains("..", StringComparison.Ordinal)
            || !domain.Contains('.', StringComparison.Ordinal))
        {
            problem = $"'{candidate}' needs a domain like 'example.com' after the '@'.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether a configured value is an unfilled example rather than a real credential.
    /// </summary>
    /// <param name="value">The configured value.</param>
    /// <param name="placeholder">The exact placeholder for that key.</param>
    /// <returns><see langword="true"/> when the value is obviously still a placeholder.</returns>
    private static bool IsPlaceholder(string value, string placeholder)
    {
        return value.Equals(placeholder, StringComparison.OrdinalIgnoreCase)
            || value.Contains("your-", StringComparison.OrdinalIgnoreCase)
            || value.Contains("sk-your", StringComparison.OrdinalIgnoreCase)
            || value.Contains("example.com", StringComparison.OrdinalIgnoreCase);
    }
}
