using System.Text;
using BeerHere.Application.Abstractions;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Account;

public sealed record ResetCandidate(UserId Id, string DisplayName);

/// <summary>Lets one reset mail through per address every 5 minutes, so nobody can be mail-bombed through the "forgot" form.</summary>
public sealed class ResetMailThrottle(TimeProvider clock)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> last = new();

    public bool Allow(string email)
    {
        var now = clock.GetUtcNow();
        var key = email.ToLowerInvariant();
        if (last.TryGetValue(key, out var at) && now - at < TimeSpan.FromMinutes(5)) return false;
        last[key] = now;
        foreach (var old in last.Where(p => now - p.Value > TimeSpan.FromMinutes(5)).Select(p => p.Key).ToList()) last.TryRemove(old, out _);
        return true;
    }
}

/// <summary>
/// Forgotten passwords. There is no e-mail to send a link by, so the owner makes a one-time link for the person and sends it to them (in a chat, say).
/// Someone who has forgotten can ask for it, which only puts a note in the owner's notifications.
/// </summary>
public sealed class PasswordResetService(IUserRepository users, IPasswordResets resets, NotificationService notifications, IEmailSender emails, ResetMailThrottle throttle)
{
    public async Task<IReadOnlyList<ResetCandidate>> SearchAsync(UserId admin, string term, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        if (term.Trim().Length < 2) return [];
        return (await users.SearchByNameAsync(term.Trim(), 12, ct)).Where(u => u.Id != User.BotId).Select(u => new ResetCandidate(u.Id, u.DisplayName)).ToList();
    }

    /// <summary>A link token for the person. Other owners cannot be reset this way: they sign in with Google, or reset their own.</summary>
    public async Task<string> CreateLinkTokenAsync(UserId admin, UserId target, CancellationToken ct = default)
    {
        await RequireOwnerAsync(admin, ct);
        var person = await users.GetAsync(target, ct) ?? throw new DomainException("Vi hittar inte den personen.");
        if (person.IsSuperAdmin && person.Id != admin) throw new DomainException("Det går inte för en annan admin.");
        var token = await resets.CreateTokenAsync(target, ct) ?? throw new DomainException("Den personen har ingen inloggning att återställa.");
        return Encode(token);
    }

    /// <summary>"I forgot": tells the owner. It says nothing to the one asking about whether the address has an account.</summary>
    public async Task RequestAsync(string? email, string? requestBaseUrl = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 200) return;
        email = email.Trim();
        if (await resets.FindByEmailAsync(email, ct) is not { } id || await users.GetAsync(id, ct) is not { } person) return;

        // With mail set up, the link goes straight to the person (at most one mail every 5 minutes per address, so nobody can be spammed).
        var baseUrl = emails.PublicUrl ?? requestBaseUrl?.TrimEnd('/');
        if (emails.IsConfigured && !string.IsNullOrEmpty(baseUrl) && throttle.Allow(email))
        {
            var token = await resets.CreateTokenAsync(id, ct);
            if (token is not null && await emails.SendAsync(email, "Nytt lösenord till BeerHere 🍺",
                    $"Hej {person.DisplayName}!\n\nHär kan du välja ett nytt lösenord (länken gäller i två timmar och går att använda en gång):\n{baseUrl}/reset/{id.Value}/{Encode(token)}\n\nOm det inte var du kan du strunta i det här mejlet.\n\n/BeerHere", ct))
                return;
        }
        var owners = (await users.ListSuperAdminsAsync(ct)).Where(a => a.Id != id).Select(a => a.Id).ToList();
        if (owners.Count == 0) return;
        await notifications.NotifyManyAsync(owners, NotificationKind.System, $"{person.DisplayName} har glömt sitt lösenord 🔑",
            "Skapa en återställningslänk och skicka den till hen.", "/admin/losenord", ct, TimeSpan.FromHours(6));
    }

    public async Task<IReadOnlyList<string>> ResetAsync(UserId user, string encodedToken, string newPassword, CancellationToken ct = default)
    {
        var token = Decode(encodedToken);
        if (token is null) return ["Länken fungerar inte. Be om en ny."];
        return await resets.ResetAsync(user, token, newPassword, ct);
    }

    public static string EncodeToken(string token) => Encode(token);

    private static string Encode(string token) => Convert.ToBase64String(Encoding.UTF8.GetBytes(token)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Decode(string text)
    {
        try
        {
            var s = text.Replace('-', '+').Replace('_', '/');
            s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
            return Encoding.UTF8.GetString(Convert.FromBase64String(s));
        }
        catch (FormatException) { return null; }
    }

    private async Task RequireOwnerAsync(UserId user, CancellationToken ct)
    {
        if (await users.GetAsync(user, ct) is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för admin.");
    }
}
