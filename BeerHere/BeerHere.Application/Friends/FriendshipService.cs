using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Friends;

public sealed class FriendshipService(
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IInviteRedemptionRepository redemptions,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task SendRequestAsync(UserId requester, UserId addressee, CancellationToken ct = default)
    {
        if (await users.GetAsync(addressee, ct) is null)
            throw new DomainException("Användaren finns inte.");

        if (await safety.IsBlockedEitherWayAsync(requester, addressee, ct))
            throw new DomainException("Det går inte att skicka en förfrågan till den här användaren.");

        if (await friendships.FindActiveBetweenAsync(requester, addressee, ct) is { } existing)
            throw new DomainException(existing.Status == FriendshipStatus.Accepted
                ? "Ni är redan vänner."
                : "Det finns redan en väntande förfrågan.");

        await friendships.AddAsync(Friendship.Request(requester, addressee, clock.GetUtcNow()), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task AcceptAsync(UserId actor, FriendshipId id, CancellationToken ct = default)
    {
        var friendship = await GetOrThrowAsync(id, ct);
        friendship.Accept(actor, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task DeclineAsync(UserId actor, FriendshipId id, CancellationToken ct = default)
    {
        var friendship = await GetOrThrowAsync(id, ct);
        friendship.Decline(actor);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<FriendsOverview> GetOverviewAsync(UserId user, CancellationToken ct = default)
    {
        var all = await friendships.ListForUserAsync(user, ct);
        var relevant = all.Where(f => f.Status != FriendshipStatus.Declined).ToList();

        var otherIds = relevant.Select(f => f.OtherParty(user)).Distinct().ToList();
        var now = clock.GetUtcNow();
        var names = (await users.GetManyAsync(otherIds, ct)).ToDictionary(u => u.Id, u => UserSummary.From(u, now));

        UserSummary Who(Friendship f) => names.GetValueOrDefault(f.OtherParty(user))
            ?? UserSummary.Unknown(f.OtherParty(user));

        var friends = relevant.Where(f => f.Status == FriendshipStatus.Accepted).Select(Who)
            .OrderBy(s => s.DisplayName).ToList();
        var incoming = relevant.Where(f => f.Status == FriendshipStatus.Pending && f.AddresseeId == user)
            .Select(f => new FriendRequestView(f.Id, Who(f), f.CreatedAt)).ToList();
        var outgoing = relevant.Where(f => f.Status == FriendshipStatus.Pending && f.RequesterId == user)
            .Select(Who).ToList();

        return new FriendsOverview(friends, incoming, outgoing);
    }

    public async Task<IReadOnlyList<UserSummary>> SearchUsersAsync(UserId searcher, string term, CancellationToken ct = default)
    {
        term = term.Trim();
        if (term.Length < 2) return [];
        var blocked = (await safety.ListBlockedEitherWayAsync(searcher, ct)).ToHashSet();
        var found = await users.SearchByNameAsync(term, 20, ct);
        return found.Where(u => u.Id != searcher && !blocked.Contains(u.Id))
            .Select(u => UserSummary.From(u, clock.GetUtcNow())).ToList();
    }

    /// <summary>Who is behind an invite link (for the page that asks "join Anna?"). Null if the code is unknown.</summary>
    public async Task<UserSummary?> PreviewInviteAsync(string code, CancellationToken ct = default)
    {
        var inviter = await FindInviterAsync(code, ct);
        return inviter is null ? null : UserSummary.From(inviter, clock.GetUtcNow());
    }

    /// <summary>
    /// Becomes friends at once with the person whose personal invite link was used. Sharing the link is
    /// the inviter's consent, so no separate request has to be accepted.
    /// </summary>
    public async Task<UserSummary> AcceptInviteAsync(UserId invitee, string code, CancellationToken ct = default)
    {
        var inviter = await FindInviterAsync(code, ct) ?? throw new DomainException("Inbjudan är ogiltig.");
        if (inviter.Id == invitee) throw new DomainException("Det här är din egen inbjudningslänk. Dela den med en vän.");
        if (await safety.IsBlockedEitherWayAsync(inviter.Id, invitee, ct))
            throw new DomainException("Det går inte att ansluta via den här inbjudan.");

        var now = clock.GetUtcNow();
        var existing = await friendships.FindActiveBetweenAsync(inviter.Id, invitee, ct);
        if (existing is null)
            await friendships.AddAsync(Friendship.CreateAccepted(inviter.Id, invitee, now), ct);
        else if (existing.Status == FriendshipStatus.Pending)
            existing.AcceptViaInvite(now);
        // already friends: nothing to do

        // Each invited person counts once, for whoever invited them first.
        var credited = !await redemptions.ExistsForInviteeAsync(invitee, ct);
        if (credited)
            await redemptions.AddAsync(InviteRedemption.Create(inviter.Id, invitee, now), ct);

        await unitOfWork.SaveChangesAsync(ct);

        if (credited) await RewardInviterAsync(inviter, invitee, ct);
        return UserSummary.From(inviter, now);
    }

    /// <summary>Every <see cref="InviteRedemption.InvitesPerFreeBeer"/>th invited friend earns a free beer from a super admin.</summary>
    private async Task RewardInviterAsync(User inviter, UserId invitee, CancellationToken ct)
    {
        var count = await redemptions.CountForInviterAsync(inviter.Id, ct);
        if (count == 0 || count % InviteRedemption.InvitesPerFreeBeer != 0) return;

        var admins = (await users.ListSuperAdminsAsync(ct)).Where(a => a.Id != inviter.Id).ToList();
        var giver = admins.FirstOrDefault()?.DisplayName ?? "BeerHere";
        await notifications.NotifyAsync(inviter.Id, NotificationKind.System, "Du har förtjänat en gratis öl 🍺",
            $"Du har bjudit in {InviteRedemption.InvitesPerFreeBeer} vänner. Visa den här notisen för {giver} så bjuder hen på en öl!",
            "/profile", ct);

        var invitedName = (await users.GetAsync(invitee, ct))?.DisplayName ?? "en vän";
        await notifications.NotifyManyAsync(admins.Select(a => a.Id), NotificationKind.System,
            $"{inviter.DisplayName} har förtjänat en gratis öl 🍺",
            $"{inviter.DisplayName} har bjudit in {count} vänner (senast {invitedName}). Bjud på en öl!", "/friends", ct);
    }

    private async Task<User?> FindInviterAsync(string code, CancellationToken ct)
    {
        code = (code ?? "").Trim().ToLowerInvariant();
        return code.Length == User.InviteCodeLength ? await users.GetByInviteCodeAsync(code, ct) : null;
    }

    private async Task<Friendship> GetOrThrowAsync(FriendshipId id, CancellationToken ct) =>
        await friendships.GetAsync(id, ct) ?? throw new DomainException("Förfrågan finns inte.");
}
