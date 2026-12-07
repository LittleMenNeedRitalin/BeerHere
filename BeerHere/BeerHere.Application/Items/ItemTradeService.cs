using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Items;

/// <summary>An item in a trade. Null details mean it is no longer there (sold, or traded away elsewhere).</summary>
public sealed record TradeItem(Guid Id, string Name, string Emoji, string BarName, Wear Wear, double Float, int Value, bool Available, InspectModel? Model = null);

public sealed record TradeView(
    Guid Id, UserSummary Other, bool Incoming, TradeStatus Status, DateTimeOffset CreatedAt, bool IsGift,
    IReadOnlyList<TradeItem> Give, IReadOnlyList<TradeItem> Receive);

public sealed record TradeOverview(IReadOnlyList<TradeView> Incoming, IReadOnlyList<TradeView> Outgoing, IReadOnlyList<TradeView> Finished);

/// <summary>Trading items with friends. Only opened items can be traded, and nothing moves until the friend says yes.</summary>
public sealed class ItemTradeService(
    IItemTradeRepository trades,
    IInventoryRepository items,
    IUserRepository users,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxPendingOffers = 10;
    public const int FinishedShown = 10;

    /// <summary>Offers a friend some of your items, and asks for some of theirs back (or nothing: a gift).</summary>
    public async Task<Guid> OfferAsync(UserId me, UserId friend, IReadOnlyCollection<Guid> give, IReadOnlyCollection<Guid> want, CancellationToken ct = default)
    {
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is not { Status: FriendshipStatus.Accepted }
            || await safety.IsBlockedEitherWayAsync(me, friend, ct))
            throw new DomainException("Byten funkar med dina vänner. Lägg till personen först.");
        if (await trades.CountPendingFromAsync(me, ct) >= MaxPendingOffers)
            throw new DomainException("Du har många erbjudanden på gång. Vänta tills några fått svar.");

        await CheckOwnedAsync(me, give, "dina", ct);
        await CheckOwnedAsync(friend, want, "din väns", ct);

        var trade = ItemTrade.Offer(me, friend, give, want, clock.GetUtcNow());
        await trades.AddAsync(trade, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var name = (await users.GetAsync(me, ct))?.DisplayName ?? "Någon";
        await notifications.NotifyAsync(friend, NotificationKind.System, trade.IsGift ? $"{name} vill ge dig något 🎁" : $"{name} vill byta föremål 🔁",
            trade.IsGift ? $"{give.Count} föremål som present." : $"{give.Count} mot {want.Count}.", "/trades", ct);
        return trade.Id;
    }

    /// <summary>The items a friend has that could be traded: opened and not in a game. Only friends can look.</summary>
    public async Task<IReadOnlyList<InventoryEntry>> FriendItemsAsync(UserId me, UserId friend, CancellationToken ct = default)
    {
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is not { Status: FriendshipStatus.Accepted }
            || await safety.IsBlockedEitherWayAsync(me, friend, ct))
            throw new DomainException("Du kan titta på dina vänners föremål.");
        return (await items.ListForUserAsync(friend, ct)).Where(i => i.IsOpen && !i.IsLocked)
            .OrderBy(i => i.Float).Select(i => InventoryService.Entry(i)).ToList();
    }

    public async Task AcceptAsync(UserId me, Guid tradeId, CancellationToken ct = default)
    {
        var trade = await LoadAsync(me, tradeId, ct);
        var now = clock.GetUtcNow();
        trade.Accept(me, now);   // checks that it is theirs to answer and has not expired

        // everything must still be where the offer says
        var give = await CheckOwnedAsync(trade.FromId, trade.OfferedIds, "avsändarens", ct);
        var want = await CheckOwnedAsync(trade.ToId, trade.RequestedIds, "dina", ct);

        var sender = await users.GetAsync(trade.FromId, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var receiver = await users.GetAsync(trade.ToId, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        foreach (var item in give) { InventoryService.ClearEquipped(sender, item.Id); item.GiveTo(trade.ToId); }
        foreach (var item in want) { InventoryService.ClearEquipped(receiver, item.Id); item.GiveTo(trade.FromId); }
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(trade.FromId, NotificationKind.System, $"{receiver.DisplayName} tackade ja 🔁",
            trade.IsGift ? "Presenten är framme." : "Bytet är klart. Titta i förrådet.", "/inventory", ct);
    }

    public async Task DeclineAsync(UserId me, Guid tradeId, CancellationToken ct = default)
    {
        var trade = await LoadAsync(me, tradeId, ct);
        trade.Decline(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task CancelAsync(UserId me, Guid tradeId, CancellationToken ct = default)
    {
        var trade = await LoadAsync(me, tradeId, ct);
        trade.Cancel(me, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<TradeOverview> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var all = await trades.ListForUserAsync(me, FinishedShown, ct);
        var changed = false;
        foreach (var t in all)
            if (t.IsExpired(now)) { t.Expire(now); changed = true; }
        if (changed) await unitOfWork.SaveChangesAsync(ct);

        var others = (await users.GetManyAsync(all.Select(t => t.FromId == me ? t.ToId : t.FromId).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        var views = new List<TradeView>();
        foreach (var t in all)
        {
            var otherId = t.FromId == me ? t.ToId : t.FromId;
            if (!others.TryGetValue(otherId, out var other)) continue;
            var give = await DescribeAsync(t.OfferedIds, ct);
            var receive = await DescribeAsync(t.RequestedIds, ct);
            // from the viewer's side: what they give and what they get
            views.Add(new TradeView(t.Id, UserSummary.From(other, now), t.ToId == me, t.Status, t.CreatedAt, t.IsGift,
                t.FromId == me ? give : receive, t.FromId == me ? receive : give));
        }
        return new TradeOverview(
            views.Where(v => v.Status == TradeStatus.Pending && v.Incoming).OrderByDescending(v => v.CreatedAt).ToList(),
            views.Where(v => v.Status == TradeStatus.Pending && !v.Incoming).OrderByDescending(v => v.CreatedAt).ToList(),
            views.Where(v => v.Status != TradeStatus.Pending).OrderByDescending(v => v.CreatedAt).ToList());
    }

    // ---- Helpers ----

    private async Task<ItemTrade> LoadAsync(UserId me, Guid id, CancellationToken ct)
    {
        var trade = await trades.GetAsync(id, ct) ?? throw new DomainException("Vi hittar inte erbjudandet.");
        if (!trade.Involves(me)) throw new DomainException("Det här erbjudandet är inte ditt.");
        return trade;
    }

    /// <summary>Loads the items and checks that they belong to the person, are opened, and are not in a game.</summary>
    private async Task<List<InventoryItem>> CheckOwnedAsync(UserId owner, IReadOnlyCollection<Guid> ids, string whose, CancellationToken ct)
    {
        var result = new List<InventoryItem>();
        foreach (var id in ids)
        {
            var item = await items.GetAsync(id, ct);
            if (item is null || item.OwnerId != owner) throw new DomainException($"Något av {whose} föremål finns inte längre.");
            if (!item.IsOpen) throw new DomainException("Öppna föremålet först, sen går det att byta.");
            if (item.IsLocked) throw new DomainException($"Något av {whose} föremål är med i ett spel just nu.");
            result.Add(item);
        }
        return result;
    }

    private async Task<IReadOnlyList<TradeItem>> DescribeAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var result = new List<TradeItem>();
        foreach (var id in ids)
        {
            var item = await items.GetAsync(id, ct);
            result.Add(item is null
                ? new TradeItem(id, "Föremålet finns inte längre", "❔", "", Wear.BattleScarred, 1, 0, false)
                : new TradeItem(id, item.Name, item.Kind.Emoji, item.BarName, item.Wear, item.Float, item.Value, true, InspectModel.From(item)));
        }
        return result;
    }
}
