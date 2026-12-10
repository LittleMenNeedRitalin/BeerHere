using BeerHere.Application.Notifications;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>
/// A joke between the owner of the app and a few chosen users ("Hampusstonemountain" and "Bantman"). Either side can tell the other "just took a dookie".
/// The chosen users can only reach the owner, not each other, and nobody else is offered it or can use it.
/// </summary>
public sealed class DookieService(IUserRepository users, NotificationService notifications)
{
    /// <summary>The users the owner shares the joke with.</summary>
    public static readonly IReadOnlyList<string> PartnerNames = ["Hampusstonemountain", "Bantman"];



    /// <summary>The user who has the gothic look switched on from the start.</summary>
    public const string GothicName = "Hampusstonemountain";

    /// <summary>The same alert is not sent again within this time.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(1);

    /// <summary>Who this user can send it to: the owner has the chosen users, a chosen user has the owner, anyone else has nobody.</summary>
    public async Task<IReadOnlyList<User>> RecipientsAsync(UserId me, CancellationToken ct = default)
    {
        var self = await users.GetAsync(me, ct);
        if (self is null) return [];

        if (self.IsSuperAdmin)
        {
            var found = new List<User>();
            foreach (var name in PartnerNames)
            {
                var matches = (await users.SearchByNameAsync(name, 5, ct)).Where(u => IsNamed(u, name)).ToList();
                if (matches.Count == 1) found.Add(matches[0]);   // two with that name: it is not clear who is meant, so neither
            }
            return found;
        }

        if (!PartnerNames.Any(name => IsNamed(self, name))) return [];
        var admins = await users.ListSuperAdminsAsync(ct);
        return admins.Count == 1 ? [admins[0]] : [];
    }

    /// <summary>Whether this user can switch the gothic look on and off in the settings: the owner of the app and the chosen users (Hampusstonemountain and Bantman).</summary>
    public async Task<bool> CanChooseGothicAsync(UserId me, CancellationToken ct = default) =>
        await users.GetAsync(me, ct) is { } self && (self.IsSuperAdmin || PartnerNames.Any(name => IsNamed(self, name)));

    /// <summary>Whether the gothic look is on from the start, until the user chooses otherwise: only for Hampusstonemountain.</summary>
    public async Task<bool> GothicByDefaultAsync(UserId me, CancellationToken ct = default) =>
        await users.GetAsync(me, ct) is { } self && IsNamed(self, GothicName);

    private static bool IsNamed(User user, string name) => string.Equals(user.DisplayName, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the joke is for this user at all (so the button is shown).</summary>
    public async Task<bool> IsInvolvedAsync(UserId me, CancellationToken ct = default) => (await RecipientsAsync(me, ct)).Count > 0;

    /// <summary>The names this user can send to, with their ids, for the buttons.</summary>
    public async Task<IReadOnlyList<(UserId Id, string Name)>> ChoicesAsync(UserId me, CancellationToken ct = default) =>
        (await RecipientsAsync(me, ct)).Select(u => (u.Id, u.DisplayName)).ToList();

    /// <summary>Tells <paramref name="to"/> (or the only one there is to tell). Returns who was told.</summary>
    public async Task<string> SendAsync(UserId me, UserId? to = null, CancellationToken ct = default)
    {
        var options = await RecipientsAsync(me, ct);
        var other = (to is null ? options.Count == 1 ? options[0] : null : options.FirstOrDefault(u => u.Id == to)) ?? throw new DomainException("Det här är inte för dig.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar dig inte.");
        await notifications.NotifyAsync(other.Id, NotificationKind.System, $"{self.DisplayName} tog just en dookie 💩", "", "/dookie", ct, Cooldown);
        return other.DisplayName;
    }
}
