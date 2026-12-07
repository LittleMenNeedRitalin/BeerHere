using BeerHere.Application.Friends;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Items;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>Someone's showcase: up to three items they show off on their profile.</summary>
public sealed record ShowcaseView(UserSummary Owner, bool Mine, IReadOnlyList<InspectModel> Items);

/// <summary>One row of the float list: a person and their cleanest item.</summary>
public sealed record FloatRow(UserSummary Person, bool IsMe, InspectModel Best, int OpenedItems);

/// <summary>The showcase on the profile and the list of who has the cleanest item among friends.</summary>
public sealed class ShowcaseService(
    IInventoryRepository items,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int FloatListSize = 20;

    /// <summary>Puts an opened item in the showcase.</summary>
    public async Task PinAsync(UserId me, Guid itemId, CancellationToken ct = default)
    {
        var account = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var item = await items.GetAsync(itemId, ct);
        if (item is null || item.OwnerId != me) throw new DomainException("Det föremålet ligger inte hos dig.");
        if (!item.IsOpen) throw new DomainException("Öppna det först, så får du se vad det är.");

        var pinned = account.ShowcaseIds.ToList();
        if (pinned.Contains(itemId)) return;
        if (pinned.Count >= User.MaxShowcase) throw new DomainException("Du har redan tre favoriter. Plocka bort en först.");
        pinned.Add(itemId);
        account.SetShowcase(pinned);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task UnpinAsync(UserId me, Guid itemId, CancellationToken ct = default)
    {
        var account = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        account.SetShowcase(account.ShowcaseIds.Where(id => id != itemId));
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>The showcase of a person. Only they and their friends can see it. Items that are gone are left out.</summary>
    public async Task<ShowcaseView> GetAsync(UserId viewer, UserId owner, CancellationToken ct = default)
    {
        if (viewer != owner)
        {
            if (await friendships.FindActiveBetweenAsync(viewer, owner, ct) is not { Status: FriendshipStatus.Accepted }
                || await safety.IsBlockedEitherWayAsync(viewer, owner, ct))
                throw new DomainException("Du kan titta på dina vänners favoriter.");
        }

        var account = await users.GetAsync(owner, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var shown = new List<InspectModel>();
        foreach (var id in account.ShowcaseIds)
            if (await items.GetAsync(id, ct) is { IsOpen: true } item && item.OwnerId == owner) shown.Add(InspectModel.From(item));
        return new ShowcaseView(UserSummary.From(account, clock.GetUtcNow()), viewer == owner, shown);
    }

    /// <summary>The cleanest (lowest float) opened item of each person among you and your friends, cleanest first.</summary>
    public async Task<IReadOnlyList<FloatRow>> FloatListAsync(UserId me, CancellationToken ct = default)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Where(f => !blocked.Contains(f)).Append(me).Distinct().ToList();
        var now = clock.GetUtcNow();
        var people = (await users.GetManyAsync(ids, ct)).ToDictionary(u => u.Id);

        var rows = new List<FloatRow>();
        foreach (var id in ids)
        {
            if (!people.TryGetValue(id, out var person)) continue;
            var opened = (await items.ListForUserAsync(id, ct)).Where(i => i.IsOpen).ToList();
            if (opened.MinBy(i => i.Float) is { } best)
                rows.Add(new FloatRow(UserSummary.From(person, now), id == me, InspectModel.From(best), opened.Count));
        }
        return rows.OrderBy(r => r.Best.Float).Take(FloatListSize).ToList();
    }
}
