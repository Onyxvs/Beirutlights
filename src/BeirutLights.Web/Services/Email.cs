using System.Net;
using System.Net.Mail;
using System.Text.Encodings.Web;
using BeirutLights.Web.Options;
using Microsoft.Extensions.Options;

namespace BeirutLights.Web.Services;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>SMTP server. Leave empty until an email account is set up: features that need email then say so.</summary>
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? UserName { get; set; }
    /// <summary>Keep out of appsettings.json: set it with user-secrets or the Email__Password environment variable.</summary>
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@beirutlights.com";
    public string FromName { get; set; } = "أضواء بيروت";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

public static class EmailHtml
{
    /// <summary>Encodes for email HTML but leaves Arabic (and all other letters) as text instead of &amp;#x…; entities.</summary>
    public static readonly HtmlEncoder Encoder = HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All);
}

public interface IEmailSender
{
    /// <summary>False when no email account is configured (production); callers must not promise an email then.</summary>
    bool CanSend { get; }
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}

/// <summary>Sends through the configured SMTP account.</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public bool CanSend => true;

    public async Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var o = options.Value;
        using var message = new MailMessage
        {
            From = new MailAddress(o.FromAddress, o.FromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true,
            BodyEncoding = System.Text.Encoding.UTF8,
            SubjectEncoding = System.Text.Encoding.UTF8
        };
        message.To.Add(to);

        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.UseSsl };
        if (!string.IsNullOrEmpty(o.UserName))
            client.Credentials = new NetworkCredential(o.UserName, o.Password);

        await client.SendMailAsync(message, ct);
        logger.LogInformation("Sent email \"{Subject}\" to {Recipient}", subject, to);
    }
}

/// <summary>Development without SMTP: the email (including any link) is written to the log instead of sent.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public bool CanSend => true;

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        logger.LogWarning("Email not sent (no SMTP configured, Development). To: {To}\nSubject: {Subject}\n{Body}", to, subject, htmlBody);
        return Task.CompletedTask;
    }
}

/// <summary>Production without SMTP: nothing can be sent, and <see cref="CanSend"/> says so.</summary>
public sealed class DisabledEmailSender : IEmailSender
{
    public bool CanSend => false;

    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default) =>
        throw new InvalidOperationException("Email is not configured (Email:Host).");
}
