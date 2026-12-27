using System.Net;
using System.Net.Mail;
using BeerHere.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>For Gmail: smtp.gmail.com.</summary>
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }

    /// <summary>For Gmail an "app password" (16 characters), not the account password. Only ever set in the server's environment.</summary>
    public string? Password { get; set; }

    /// <summary>The sender address. Gmail rewrites it to the account's own address.</summary>
    public string? From { get; set; }
    public string FromName { get; set; } = "BeerHere";
    public string? PublicUrl { get; set; }
}

internal sealed class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private EmailOptions O => options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(O.Host) && !string.IsNullOrWhiteSpace(O.User) && !string.IsNullOrWhiteSpace(O.Password);

    public string? PublicUrl => string.IsNullOrWhiteSpace(O.PublicUrl) ? null : O.PublicUrl.Trim().TrimEnd('/');

    public async Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        if (!IsConfigured) return false;
        try
        {
            using var client = new SmtpClient(O.Host!.Trim(), O.Port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(O.User!.Trim(), O.Password!.Replace(" ", "")),
                Timeout = 15000,
            };
            var from = new MailAddress(string.IsNullOrWhiteSpace(O.From) ? O.User!.Trim() : O.From.Trim(), O.FromName);
            using var message = new MailMessage(from, new MailAddress(to)) { Subject = subject, Body = body, IsBodyHtml = false };
            await client.SendMailAsync(message, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never log the address or the password.
            logger.LogWarning(ex, "Could not send e-mail ({Type})", ex.GetType().Name);
            return false;
        }
    }
}
