namespace BeerHere.Application.Abstractions;

/// <summary>Sends plain e-mail. Not configured on every install: check <see cref="IsConfigured"/> first.</summary>
public interface IEmailSender
{
    bool IsConfigured { get; }

    /// <summary>The address the app is reached on (e.g. https://beerhere.se), used for links in mails. Null: use the address of the request.</summary>
    string? PublicUrl { get; }

    /// <summary>True when the mail was handed to the mail server. Never throws.</summary>
    Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default);
}
