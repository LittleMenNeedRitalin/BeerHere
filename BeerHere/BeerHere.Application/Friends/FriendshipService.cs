using BeerHere.Domain.Friendships;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Friends;

public sealed class FriendshipService(
    IUserRepository users,
    IFriendshipRepository friendships,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task SendRequestAsync(UserId requester, UserId addressee, CancellationToken ct = default)
    {
        if (await users.GetAsync(addressee, ct) is null)
            throw new DomainException("Användaren finns inte.");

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
        var names = new Dictionary<UserId, UserSummary>();
        foreach (var id in otherIds)
            if (await users.GetAsync(id, ct) is { } u)
                names[id] = new UserSummary(u.Id, u.DisplayName);

        UserSummary Who(Friendship f) => names.GetValueOrDefault(f.OtherParty(user))
            ?? new UserSummary(f.OtherParty(user), "Okänd");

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
        var found = await users.SearchByNameAsync(term, 20, ct);
        return found.Where(u => u.Id != searcher)
            .Select(u => new UserSummary(u.Id, u.DisplayName)).ToList();
    }

    private async Task<Friendship> GetOrThrowAsync(FriendshipId id, CancellationToken ct) =>
        await friendships.GetAsync(id, ct) ?? throw new DomainException("Förfrågan finns inte.");
}
