using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Fun;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Fun;

/// <summary>A weapon skin of the user that can be used in a duel.</summary>
public sealed record SprayWeapon(Guid ItemId, string Name, string Slug, double Float);

/// <summary>One duel as the page shows it. The hits are in wall units around the middle (0, 0).</summary>
public sealed record SprayDuelView(
    Guid Id, SprayDuelStatus Status, int Stake, UserSummary Challenger, UserSummary Opponent, DateTimeOffset CreatedAt,
    string ChallengerWeapon, string ChallengerSlug, string? OpponentWeapon, string? OpponentSlug,
    IReadOnlyList<(double X, double Y)> ChallengerHits, IReadOnlyList<(double X, double Y)> OpponentHits,
    double? ChallengerScore, double? OpponentScore, UserId? WinnerId, bool Draw, bool IAmChallenger);

/// <summary>Spray duels: two friends, a stake each, a weapon skin each, and a magazine emptied at the same wall.</summary>
public sealed class SprayDuelService(
    ISprayDuelRepository duels,
    IUserRepository users,
    IFriendshipRepository friendships,
    IInventoryRepository items,
    NotificationService notifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    private const string Link = "/spray";

    // One answer at a time per duel: accepting and taking it back at the same moment must not both be paid out.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SemaphoreSlim> Gates = new();

    private static async Task<T> OneAtATimeAsync<T>(Guid duelId, Func<Task<T>> action, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(duelId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await action(); }
        finally { gate.Release(); }
    }

    /// <summary>The user's own opened skins of a weapon that can be used.</summary>
    public async Task<IReadOnlyList<SprayWeapon>> MyWeaponsAsync(UserId me, CancellationToken ct = default) =>
        (await items.ListForUserAsync(me, ct)).Where(i => i.IsSkin && i.IsOpen && !i.IsLocked && SprayShooting.SlugOf(i.SkinName) is not null)
            .Select(i => new SprayWeapon(i.Id, i.SkinName!, SprayShooting.SlugOf(i.SkinName)!, i.Float)).OrderBy(w => w.Name).ToList();

    private async Task<InventoryItem> WeaponAsync(UserId owner, Guid itemId, CancellationToken ct)
    {
        var item = await items.GetAsync(itemId, ct);
        if (item is null || item.OwnerId != owner || !item.IsSkin || !item.IsOpen || item.IsLocked || SprayShooting.SlugOf(item.SkinName) is null)
            throw new DomainException("Det vapnet går inte att använda. Välj ett öppnat skin av AK-47, M4A4, M4A1-S eller Desert Eagle.");
        return item;
    }

    public async Task<Guid> ChallengeAsync(UserId me, UserId friend, Guid itemId, int stake, CancellationToken ct = default)
    {
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is null) throw new DomainException("Du kan bara utmana dina vänner.");
        var weapon = await WeaponAsync(me, itemId, ct);
        var account = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        var other = await users.GetAsync(friend, ct) ?? throw new DomainException("Vi hittar inte din vän.");
        var now = clock.GetUtcNow();

        var open = (await duels.ListForUserAsync(me, 40, ct)).Count(d => d.Status == SprayDuelStatus.Open && !d.IsExpired(now) && d.ChallengerId == me);
        if (open >= 5) throw new DomainException("Du har redan fem utmaningar ute. Vänta tills någon svarat.");

        var duel = SprayDuel.Open(me, friend, stake, weapon.Id, weapon.SkinName!, weapon.Float, now);
        account.TakeCoins(stake);   // held until it is settled
        await duels.AddAsync(duel, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(friend, NotificationKind.System, $"{account.DisplayName} utmanar dig på en spray-duell 🔫", $"Insats {stake} mynt. Svara inom ett dygn.", Link, ct);
        return duel.Id;
    }

    /// <summary>Takes the challenge with a weapon of one's own: the stake is paid, both magazines are emptied and the winner gets both stakes.</summary>
    public Task<SprayDuelView> AcceptAsync(UserId me, Guid duelId, Guid itemId, CancellationToken ct = default) => OneAtATimeAsync(duelId, () => AcceptCoreAsync(me, duelId, itemId, ct), ct);

    private async Task<SprayDuelView> AcceptCoreAsync(UserId me, Guid duelId, Guid itemId, CancellationToken ct)
    {
        var duel = await duels.GetAsync(duelId, ct) ?? throw new DomainException("Vi hittar inte utmaningen.");
        if (duel.OpponentId != me) throw new DomainException("Den utmaningen är inte till dig.");
        var now = clock.GetUtcNow();
        if (duel.IsExpired(now)) { await ExpireAsync(duel, now, ct); throw new DomainException("Utmaningen hann gå ut."); }
        if (duel.Status != SprayDuelStatus.Open) throw new DomainException("Utmaningen är inte öppen längre.");

        var mine = await WeaponAsync(me, itemId, ct);
        var challenger = await users.GetAsync(duel.ChallengerId, ct) ?? throw new DomainException("Vi hittar inte utmanaren.");
        var self = await users.GetAsync(me, ct) ?? throw new DomainException("Hittade inte ditt konto.");
        self.TakeCoins(duel.Stake);

        var random = Random.Shared;
        var hitsA = SprayShooting.Shoot(SprayShooting.SlugOf(duel.ChallengerWeapon)!, duel.ChallengerFloat, random);
        var hitsB = SprayShooting.Shoot(SprayShooting.SlugOf(mine.SkinName)!, mine.Float, random);
        duel.Finish(mine.Id, mine.SkinName!, mine.Float, SprayShooting.Pack(hitsA), SprayShooting.Pack(hitsB), SprayShooting.Score(hitsA), SprayShooting.Score(hitsB), now);

        // the stakes: the winner takes both, a draw gives each their own back
        if (duel.Draw) { challenger.GiveCoins(duel.Stake); self.GiveCoins(duel.Stake); }
        else (duel.WinnerId == challenger.Id ? challenger : self).GiveCoins(duel.Stake * 2);
        await unitOfWork.SaveChangesAsync(ct);

        var result = duel.Draw ? "Det blev oavgjort. Alla fick tillbaka sin insats." : duel.WinnerId == me ? $"{self.DisplayName} vann {duel.Stake} mynt." : $"Du vann {duel.Stake} mynt!";
        await notifications.NotifyAsync(challenger.Id, NotificationKind.System, "Spray-duellen är avgjord 🔫", result, Link, ct);
        return await ViewAsync(duel, me, ct);
    }

    public Task DeclineAsync(UserId me, Guid duelId, CancellationToken ct = default) => OneAtATimeAsync(duelId, async () => { await DeclineCoreAsync(me, duelId, ct); return true; }, ct);

    private async Task DeclineCoreAsync(UserId me, Guid duelId, CancellationToken ct)
    {
        var duel = await duels.GetAsync(duelId, ct) ?? throw new DomainException("Vi hittar inte utmaningen.");
        if (duel.OpponentId != me) throw new DomainException("Den utmaningen är inte till dig.");
        await RefundAsync(duel, SprayDuelStatus.Declined, ct);
    }

    public Task CancelAsync(UserId me, Guid duelId, CancellationToken ct = default) => OneAtATimeAsync(duelId, async () => { await CancelCoreAsync(me, duelId, ct); return true; }, ct);

    private async Task CancelCoreAsync(UserId me, Guid duelId, CancellationToken ct)
    {
        var duel = await duels.GetAsync(duelId, ct) ?? throw new DomainException("Vi hittar inte utmaningen.");
        if (duel.ChallengerId != me) throw new DomainException("Det är inte din utmaning.");
        await RefundAsync(duel, SprayDuelStatus.Cancelled, ct);
    }

    private async Task RefundAsync(SprayDuel duel, SprayDuelStatus status, CancellationToken ct)
    {
        var challenger = await users.GetAsync(duel.ChallengerId, ct) ?? throw new DomainException("Vi hittar inte utmanaren.");
        duel.Close(status, clock.GetUtcNow());
        challenger.GiveCoins(duel.Stake);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task ExpireAsync(SprayDuel duel, DateTimeOffset now, CancellationToken ct)
    {
        var challenger = await users.GetAsync(duel.ChallengerId, ct);
        duel.Close(SprayDuelStatus.Expired, now);
        challenger?.GiveCoins(duel.Stake);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>The user's duels, newest first. A challenge nobody answered in a day is closed here and its coins paid back.</summary>
    public async Task<IReadOnlyList<SprayDuelView>> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var mine = await duels.ListForUserAsync(me, 30, ct);
        foreach (var old in mine.Where(d => d.IsExpired(now))) await ExpireAsync(old, now, ct);

        var shown = mine.Where(d => d.Status is SprayDuelStatus.Open or SprayDuelStatus.Finished).OrderByDescending(d => d.CreatedAt).ToList();
        var views = new List<SprayDuelView>();
        foreach (var d in shown) views.Add(await ViewAsync(d, me, ct));
        return views;
    }

    private async Task<SprayDuelView> ViewAsync(SprayDuel d, UserId me, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var people = (await users.GetManyAsync([d.ChallengerId, d.OpponentId], ct)).ToDictionary(u => u.Id);
        UserSummary Who(UserId id) => people.TryGetValue(id, out var u) ? UserSummary.From(u, now) : UserSummary.Unknown(id);
        return new SprayDuelView(d.Id, d.Status, d.Stake, Who(d.ChallengerId), Who(d.OpponentId), d.CreatedAt,
            d.ChallengerWeapon, SprayShooting.SlugOf(d.ChallengerWeapon) ?? "", d.OpponentWeapon, SprayShooting.SlugOf(d.OpponentWeapon),
            SprayShooting.Unpack(d.ChallengerHits), SprayShooting.Unpack(d.OpponentHits), d.ChallengerScore, d.OpponentScore, d.WinnerId, d.Draw, d.ChallengerId == me);
    }
}
