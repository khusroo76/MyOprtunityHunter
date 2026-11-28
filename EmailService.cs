using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace OpportunityHunter;

/// <summary>
/// Sends plain-text email through Gmail's SMTP submission endpoint using MailKit.
/// </summary>
public sealed class EmailService
{
    private const string SmtpHost = "smtp.gmail.com";
    private const int SmtpPort = 587;
    private const string DisplayName = "Md. Akmal Hussain";

    private readonly string _gmailAddress;
    private readonly string _appPassword;

    /// <summary>
    /// Initializes a new instance for a specific Gmail account.
    /// </summary>
    /// <param name="gmailAddress">The sending Gmail address.</param>
    /// <param name="appPassword">The 16-character Google app password; spaces are ignored.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="gmailAddress"/> or <paramref name="appPassword"/> is null, empty, or whitespace.
    /// </exception>
    public EmailService(string gmailAddress, string appPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gmailAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(appPassword);

        _gmailAddress = gmailAddress.Trim();
        _appPassword = appPassword.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
    }

    /// <summary>
    /// Connects to Gmail over STARTTLS, authenticates, sends the message, then disconnects with QUIT.
    /// </summary>
    /// <param name="toAddress">The recipient address.</param>
    /// <param name="subject">The message subject.</param>
    /// <param name="body">The plain-text message body.</param>
    /// <param name="attachments">
    /// Optional file paths to attach. Paths that no longer exist are skipped with a warning; when no attachment
    /// exists the message is sent as plain text only.
    /// </param>
    /// <param name="ct">Cancellation token for the SMTP operations.</param>
    /// <returns>A task that completes once the message has been accepted by the server.</returns>
    /// <exception cref="ArgumentException">Thrown when an address, the subject, or the body is null, empty, or whitespace.</exception>
    /// <exception cref="MailKit.Net.Smtp.SmtpCommandException">Thrown when the server rejects the message or the credentials.</exception>
    /// <exception cref="MailKit.Net.Smtp.SmtpProtocolException">Thrown when the SMTP conversation fails.</exception>
    public async Task SendAsync(
        string toAddress,
        string subject,
        string body,
        IReadOnlyList<string>? attachments = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(DisplayName, _gmailAddress));
        message.To.Add(MailboxAddress.Parse(toAddress.Trim()));
        message.Subject = subject;
        message.Body = CreateBody(body, attachments);

        using var client = new SmtpClient();

        // MailKit's default (true) makes every Gmail send fail on macOS: smtp.gmail.com now publishes only a
        // CRL, and .NET on macOS cannot complete a CRL-only revocation check, so ConnectAsync throws
        // "An incomplete certificate revocation check occurred" even though the certificate is valid.
        // Keep the check on platforms that can complete it; the chain, host name and expiry are still validated.
        client.CheckCertificateRevocation = !OperatingSystem.IsMacOS();

        await client.ConnectAsync(SmtpHost, SmtpPort, SecureSocketOptions.StartTls, ct).ConfigureAwait(false);
        await client.AuthenticateAsync(_gmailAddress, _appPassword, ct).ConfigureAwait(false);
        await client.SendAsync(message, ct).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds the message body: plain text when there is nothing to attach, otherwise a multipart body carrying the
    /// short text version plus one attachment per existing file.
    /// </summary>
    /// <param name="body">The short plain-text body.</param>
    /// <param name="attachments">The candidate attachment paths.</param>
    /// <returns>The body to assign to the message.</returns>
    private static MimeEntity CreateBody(string body, IReadOnlyList<string>? attachments)
    {
        if (attachments is null || attachments.Count == 0)
        {
            return new TextPart("plain") { Text = body };
        }

        var existingFiles = new List<string>();
        foreach (string path in attachments)
        {
            if (File.Exists(path))
            {
                existingFiles.Add(path);
            }
            else
            {
                Console.Error.WriteLine($"[warning] Email: attachment not found and was skipped: {path}");
            }
        }

        if (existingFiles.Count == 0)
        {
            return new TextPart("plain") { Text = body };
        }

        // Kept alive rather than disposed here: MailKit documents this pattern, and the builder's attachments are
        // read when the message is serialized by SendAsync.
        var builder = new BodyBuilder { TextBody = body };
        foreach (string path in existingFiles)
        {
            builder.Attachments.Add(path);
        }

        return builder.ToMessageBody();
    }
}
