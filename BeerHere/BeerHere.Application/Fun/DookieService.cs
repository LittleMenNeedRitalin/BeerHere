using BeerHere.Application.Notifications;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>
/// A joke between two people only: the owner of the app and the user "Hampusstonemountain". Either can tell the other "just took a dookie".
/// Nobody else is offered it, and nobody else can use it.
/// </summary>
public sealed class DookieService(IUserRepository users, NotificationService notifications)
{
    /// <summary>The name of the user the owner shares the joke with.</summary>
    public const string PartnerName = "Hampusstonemountain";

    /// <summary>The same alert is not sent again within this time.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(1);

    /// <summary>The one person this user can send it to, or null if the user is not part of the joke.</summary>
    public async Task<User?> OtherAsync(UserId me, CancellationToken ct = default)
    {
        var self = await users.GetAsync(me, ct);
        if (self is null) return null;

        if (self.IsSuperAdmin)
        {
            var matches = (await users.SearchByNameAsync(PartnerName, 5, ct)).Where(IsPartner).ToList();
            return matches.Count == 1 ? matches[0] : null;   // two with that name: it is not clear who is meant
        }

        if (!IsPartner(self)) return null;
        var admins = await users.ListSuperAdminsAsync(ct);
        return admins.Count == 1 ? admins[0] : null;
    }

    /// <summary>Whether this user always gets the gothic look: Hampusstonemountain and the owner of the app.</summary>
    public async Task<bool> SeesGothicAsync(UserId me, CancellationToken ct = default) =>
        await users.GetAsync(me, ct) is { } self && (self.IsSuperAdmin || IsPartner(self));

    private static bool IsPartner(User user) => string.Equals(user.DisplayName, PartnerName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the joke is for this user at all (so the button is shown).</summary>
    public async Task<bool> IsInvolvedAsync(UserId me, CancellationToken ct = default) => await OtherAsync(me, ct) is not null;

    /// <summary>Tells the other one. Returns who was told.</summary>
    public async Task<string> SendAsync(UserId me, CancellationToken ct = default)
    {
        var other = await OtherAsync(me, ct) ?? throw new DomainException("Det här är inte för dig.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar dig inte.");
        await notifications.NotifyAsync(other.Id, NotificationKind.System, $"{self.DisplayName} tog just en dookie 💩", "", "/dookie", ct, Cooldown);
        return other.DisplayName;
    }
}
