using BeerHere.Application.Chess;
using BeerHere.Application.Friends;
using BeerHere.Application.Notifications;
using BeerHere.Application.Items;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Items;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pool;
using BeerHere.Domain.Safety;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Pool;

public enum BreakChoice { Me, Friend, Random }

public sealed record PoolPlayer(UserSummary User, bool IsMe, bool Online, PoolGroup Group, IReadOnlyList<int> BallsLeft, int Coins, CueLook? Cue = null);

/// <summary>An item put up as a stake, as both players see it.</summary>
public sealed record PoolStakeItem(string Name, string Emoji, string BarName, Wear Wear, double Float, int Value, bool Mine, InspectModel? Model = null);

/// <summary>One game as one of the two players sees it.</summary>
public sealed record PoolGameView(
    Guid Id,
    PoolStatus Status,
    PoolVariant Variant,
    int Stake,
    bool StakesTaken,
    string ShotClockLabel,
    bool IsLive,
    bool IAmChallenger,
    DateTimeOffset InviteExpiresAt,
    IReadOnlyList<double> BallX,
    IReadOnlyList<double> BallY,
    IReadOnlyList<bool> BallPotted,
    int ShotCount,
    string LastShot,
    UserId? LastShotBy,
    IReadOnlyList<int> LastShotPotted,
    string? LastShotFoul,
    bool MyTurn,
    BallInHand BallInHand,
    DateTimeOffset? TurnEndsAt,
    DateTimeOffset ServerNow,
    PoolPlayer Me,
    PoolPlayer Opponent,
    bool TableBroken,
    string? ResultText,
    FeltLook? MyFelt = null,
    PoolStakeItem? MyStakeItem = null,
    PoolStakeItem? TheirStakeItem = null,
    bool WantsStakeItem = false,
    bool MustCallPocket = false,
    int ShotSeconds = 0,
    bool VersusBot = false);

/// <summary>Plays the computer's shot a little later, after the person has had time to see their own.</summary>
public interface IBotScheduler
{
    void Schedule(Guid gameId, TimeSpan delay);
}

public sealed record PoolListItem(
    Guid Id, UserSummary Opponent, bool Online, PoolVariant Variant, PoolStatus Status, string ShotClockLabel, bool IsLive, int Stake,
    bool MyTurn, bool IAmChallenger, string? ResultText, DateTimeOffset UpdatedAt, bool ItemStake = false, bool VersusBot = false);

public sealed record PoolOverview(
    int Coins,
    IReadOnlyList<PoolListItem> Invitations,
    IReadOnlyList<PoolListItem> Sent,
    IReadOnlyList<PoolListItem> Playing,
    IReadOnlyList<PoolListItem> Finished);

public sealed class PoolService(
    IPoolRepository games,
    IUserRepository users,
    IInventoryRepository items,
    InventoryService inventory,
    IFriendshipRepository friendships,
    ISafetyRepository safety,
    NotificationService notifications,
    IBotScheduler bots,
    IRealtimeHub hub,
    IGameEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public const int MaxOpenGames = 20;
    public const int FinishedShown = 15;

    // ---- Challenge ----

    /// <summary>
    /// Challenges a friend. A live game needs the friend to be online now. The stake is in coins; both players must have that many,
    /// and the winner takes both stakes.
    /// </summary>
    public async Task<Guid> ChallengeAsync(UserId me, UserId friend, ShotClock shotClock, PoolVariant variant, int stake, BreakChoice breaks, Guid? stakeItemId = null, CancellationToken ct = default)
    {
        ShotClock.Validate(shotClock);
        if (me == friend) throw new DomainException("Det är roligare med en kompis, välj någon annan.");
        if (await friendships.FindActiveBetweenAsync(me, friend, ct) is not { Status: FriendshipStatus.Accepted }
            || await safety.IsBlockedEitherWayAsync(me, friend, ct))
            throw new DomainException("Du kan bjuda in dina vänner. Lägg till personen först.");
        if (shotClock.IsLive && !hub.IsOnline(friend))
            throw new DomainException("Vännen är inte online just nu. Välj dagsbiljard, så kan vännen svara när det passar.");
        if (await games.FindOpenBetweenAsync(me, friend, ct) is not null)
            throw new DomainException("Ni har redan ett parti eller en inbjudan på gång.");
        if (await games.CountOpenForUserAsync(me, ct) >= MaxOpenGames || await games.CountOpenForUserAsync(friend, ct) >= MaxOpenGames)
            throw new DomainException("Du har många partier igång. Avsluta något först.");

        var challenger = await users.GetAsync(me, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var invitee = await users.GetAsync(friend, ct) ?? throw new DomainException("Vi hittar inte vännen.");
        if (!challenger.CanAfford(stake)) throw new DomainException($"Du har bara {challenger.Coins} mynt.");
        if (!invitee.CanAfford(stake)) throw new DomainException($"{invitee.DisplayName} har bara {invitee.Coins} mynt.");

        var iBreak = breaks switch { BreakChoice.Me => true, BreakChoice.Friend => false, _ => Random.Shared.Next(2) == 0 };
        var game = PoolGame.Challenge(me, friend, iBreak, shotClock, variant, stake, clock.GetUtcNow(), stakeItemId);
        if (stakeItemId is { } itemId) (await OwnedStakeItemAsync(me, itemId, ct)).LockFor(game.Id);   // held until the game is over
        await games.AddAsync(game, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyAsync(friend, NotificationKind.System, $"{challenger.DisplayName} utmanar dig på biljard 🎱",
            $"{VariantName(variant)}, {shotClock.Label}{(stake > 0 ? $", insats {stake} mynt" : "")}{(stakeItemId is not null ? ", och ett föremål" : "")}.", $"/pool/{game.Id}", ct);
        return game.Id;
    }

    public async Task AcceptAsync(UserId me, Guid gameId, Guid? stakeItemId = null, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        var now = clock.GetUtcNow();
        if (game.ExpireInviteIfOld(now))
        {
            await ChangedAsync(game, ct);
            throw new DomainException("Inbjudan hann gå ut. Bjud in igen!");
        }

        var challenger = await users.GetAsync(game.ChallengerId, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        var invitee = await users.GetAsync(game.InviteeId, ct) ?? throw new DomainException("Vi hittar ingen sådan person.");
        if (!challenger.CanAfford(game.Stake)) throw new DomainException($"{challenger.DisplayName} har inte tillräckligt med mynt längre.");
        if (!invitee.CanAfford(game.Stake)) throw new DomainException($"Du har inte tillräckligt med mynt ({invitee.Coins}).");

        game.Accept(me, now, stakeItemId);
        if (stakeItemId is { } mine) (await OwnedStakeItemAsync(me, mine, ct)).LockFor(game.Id);
        // both stakes are held until the game is over
        challenger.TakeCoins(game.Stake);
        invitee.TakeCoins(game.Stake);
        game.MarkStakesTaken();
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);

        await notifications.NotifyAsync(game.ChallengerId, NotificationKind.System, $"{invitee.DisplayName} tackade ja 🎱",
            game.TurnId == game.ChallengerId ? "Du bryter." : "Din vän bryter.", $"/pool/{game.Id}", ct);
    }

    public async Task DeclineAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Decline(me, clock.GetUtcNow());
        await ChangedAsync(game, ct);
    }

    public async Task CancelAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Cancel(me, clock.GetUtcNow());
        await ChangedAsync(game, ct);
    }

    // ---- Playing ----

    /// <summary>Takes a shot. The angle is in radians and the power from 0 to 1; the cue ball position is only used when it is in hand.</summary>
    public async Task ShootAsync(UserId me, Guid gameId, double angle, double power, double? cueX, double? cueY,
        double spinSide = 0, double spinFollow = 0, int? calledPocket = null, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        var now = clock.GetUtcNow();
        if (game.PassTurnIfLate(now))
        {
            await ChangedAsync(game, ct);
            throw new DomainException("Tiden tog slut, så skottet gick till din vän.");
        }

                game.Shoot(me, angle, power, cueX, cueY, now, spinSide, spinFollow, calledPocket);
        await ChangedAsync(game, ct);
        if (!game.IsFinished && game.TurnId == PoolBot.BotId) bots.Schedule(game.Id, BotDelay(game));

        if (!game.IsFinished && game.TurnId is { } next && next != me && next != PoolBot.BotId && (!game.ShotClock.IsLive || !hub.IsOnline(next)))
            await notifications.NotifyAsync(next, NotificationKind.System, "Din tur på biljard 🎱",
                game.LastShotFoul is { } foul ? $"Foul: {foul}. Du har vita bollen i hand." : "Det är din tur att skjuta.", $"/pool/{game.Id}", ct);
    }

    // ---- Playing against the computer ----

    /// <summary>Starts a game against the computer. Nothing is at stake, and there is no clock to run out.</summary>
    public async Task<Guid> StartBotGameAsync(UserId me, PoolVariant variant, BotLevel level, BreakChoice breaks, CancellationToken ct = default)
    {
        await EnsureBotAsync(ct);
        if (await games.FindOpenBetweenAsync(me, PoolBot.BotId, ct) is not null) throw new DomainException("Du har redan ett parti mot datorn. Avsluta det först.");
        if (await games.CountOpenForUserAsync(me, ct) >= MaxOpenGames) throw new DomainException("Du har många partier igång. Avsluta något först.");

        var now = clock.GetUtcNow();
        var iBreak = breaks switch { BreakChoice.Me => true, BreakChoice.Friend => false, _ => Random.Shared.Next(2) == 0 };
        var game = PoolGame.Challenge(me, PoolBot.BotId, iBreak, ShotClock.Daily(48), variant, 0, now);
        game.Accept(PoolBot.BotId, now);
        game.SetBotLevel((int)level);
        await games.AddAsync(game, ct);
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
        if (game.TurnId == PoolBot.BotId) bots.Schedule(game.Id, TimeSpan.FromSeconds(1.5));
        return game.Id;
    }

    /// <summary>The computer takes its shot, if it is its turn. Called after a short wait, and again by the sweep if that was ever lost.</summary>
    public async Task BotMoveAsync(Guid gameId, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct);
        if (game is not { Status: PoolStatus.Active } || game.TurnId != PoolBot.BotId) return;

        var choice = PoolBot.Choose(game, PoolBot.BotId, (BotLevel)game.BotLevel, Random.Shared);
        game.Shoot(PoolBot.BotId, choice.Angle, choice.Power, choice.CueX, choice.CueY, clock.GetUtcNow(), choice.SpinSide, choice.SpinFollow, choice.CalledPocket);
        await ChangedAsync(game, ct);
        if (!game.IsFinished && game.TurnId == PoolBot.BotId) bots.Schedule(game.Id, BotDelay(game));   // it potted a ball and shoots again
    }

    /// <summary>How long to wait before the computer shoots: the time the last shot takes to play and a moment to think.</summary>
    private static TimeSpan BotDelay(PoolGame game) => TimeSpan.FromSeconds(Math.Clamp(game.LastShotSeconds + 1.8, 1.5, 14));

    private async Task EnsureBotAsync(CancellationToken ct)
    {
        if (await users.GetAsync(PoolBot.BotId, ct) is not null) return;
        var now = clock.GetUtcNow();
        await users.AddAsync(User.Register(PoolBot.BotId, "Datorn", new DateOnly(1990, 1, 1), DateOnly.FromDateTime(now.UtcDateTime)), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ResignAsync(UserId me, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(me, gameId, ct);
        game.Resign(me, clock.GetUtcNow());
        await ChangedAsync(game, ct);
    }

    // ---- Reading ----

    /// <summary>The game as the viewer sees it. Looking at it also settles a turn clock that has run out.</summary>
    public async Task<PoolGameView> GetAsync(UserId viewer, Guid gameId, CancellationToken ct = default)
    {
        var game = await LoadAsync(viewer, gameId, ct);
        var now = clock.GetUtcNow();
        if (game.ExpireInviteIfOld(now) || game.PassTurnIfLate(now)) await ChangedAsync(game, ct);
        return await ViewAsync(game, viewer, now, ct);
    }

    public async Task<PoolOverview> ListAsync(UserId me, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var all = await games.ListForUserAsync(me, FinishedShown, ct);
        foreach (var g in all)
            if (g.ExpireInviteIfOld(now) || g.PassTurnIfLate(now)) await ChangedAsync(g, ct);

        var opponents = (await users.GetManyAsync(all.Select(g => g.OpponentOf(me)).Distinct().ToList(), ct)).ToDictionary(u => u.Id);
        PoolListItem Item(PoolGame g) => new(g.Id, UserSummary.From(opponents[g.OpponentOf(me)], now), hub.IsOnline(g.OpponentOf(me)),
            g.Variant, g.Status, g.ShotClock.Label, g.ShotClock.IsLive, g.Stake, g.TurnId == me, g.ChallengerId == me,
            g.IsFinished ? ResultText(g, me) : null, g.UpdatedAt, g.ChallengerItemId is not null, g.VersusBot);

        var visible = all.Where(g => opponents.ContainsKey(g.OpponentOf(me))).ToList();
        var coins = (await users.GetAsync(me, ct))?.Coins ?? 0;
        return new PoolOverview(coins,
            visible.Where(g => g.Status == PoolStatus.Invited && g.ChallengerId != me).Select(Item).ToList(),
            visible.Where(g => g.Status == PoolStatus.Invited && g.ChallengerId == me).Select(Item).ToList(),
            visible.Where(g => g.Status == PoolStatus.Active).Select(Item).OrderByDescending(i => i.MyTurn).ThenByDescending(i => i.UpdatedAt).ToList(),
            visible.Where(g => g.Status == PoolStatus.Finished).Select(Item).OrderByDescending(i => i.UpdatedAt).ToList());
    }

    /// <summary>The user's friends who can be challenged (not blocked), with whoever is online first, and how many coins each has.</summary>
    public async Task<IReadOnlyList<(UserSummary Friend, bool Online, int Coins)>> ListFriendsAsync(UserId me, CancellationToken ct = default)
    {
        var blocked = (await safety.ListBlockedEitherWayAsync(me, ct)).ToHashSet();
        var ids = (await friendships.ListFriendIdsAsync(me, ct)).Where(f => !blocked.Contains(f)).ToList();
        var now = clock.GetUtcNow();
        return (await users.GetManyAsync(ids, ct))
            .Select(u => (Friend: UserSummary.From(u, now), Online: hub.IsOnline(u.Id), u.Coins))
            .OrderByDescending(x => x.Online).ThenBy(x => x.Friend.DisplayName).ToList();
    }

    // ---- Background sweep ----

    /// <summary>Called every few seconds: passes the turn when time has run out and clears old invitations, also when nobody is watching.</summary>
    public async Task SweepAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        foreach (var game in await games.ListOpenAsync(ct))
        {
            if (game.ExpireInviteIfOld(now) || game.PassTurnIfLate(now)) await ChangedAsync(game, ct);
            // a computer game that is waiting for the computer (the wait was lost, say in a restart) gets it going again
            else if (game.Status == PoolStatus.Active && game.TurnId == PoolBot.BotId && now - game.UpdatedAt > TimeSpan.FromSeconds(8)) await BotMoveAsync(game.Id, ct);
        }
    }

    // ---- Helpers ----

    private async Task<PoolGame> LoadAsync(UserId me, Guid gameId, CancellationToken ct)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new DomainException("Det partiet hittar vi inte.");
        if (!game.Involves(me)) throw new DomainException("Du är inte med i det här partiet.");
        return game;
    }

    /// <summary>Saves a change, pays the winner if the game just ended, tells the open pages, and tells the players about a result.</summary>
    private async Task ChangedAsync(PoolGame game, CancellationToken ct)
    {
        var justFinished = game.IsFinished && !game.Settled;
        if (justFinished) await SettleAsync(game, ct);
        if ((game.IsFinished || game.Status is PoolStatus.Declined or PoolStatus.Cancelled) && !game.ItemsSettled) await SettleItemsAsync(game, ct);
        await unitOfWork.SaveChangesAsync(ct);
        events.Publish(game.Id);
        if (justFinished) await NotifyFinishedAsync(game, ct);
    }

    /// <summary>The winner takes both stakes. Only ever paid once.</summary>
    private async Task SettleAsync(PoolGame game, CancellationToken ct)
    {
        if (game.Stake > 0 && game.StakesTaken && game.WinnerId is { } winner && await users.GetAsync(winner, ct) is { } account)
            account.GiveCoins(game.Stake * 2);
        await CountStatTrakAsync(game, ct);
        game.MarkSettled();
    }

    /// <summary>The cue the winner played with counts one more win, like the counter on a StatTrak.</summary>
    private async Task CountStatTrakAsync(PoolGame game, CancellationToken ct)
    {
        if (game.WinnerId is not { } winner || await users.GetAsync(winner, ct) is not { CueItemId: { } cueId }) return;
        if (await items.GetAsync(cueId, ct) is { } cue && cue.OwnerId == winner) cue.CountWin();
    }

    /// <summary>A finished game gives both stake items to the winner. A game that never started gives them back (unlocked).</summary>
    private async Task SettleItemsAsync(PoolGame game, CancellationToken ct)
    {
        foreach (var id in new[] { game.ChallengerItemId, game.InviteeItemId })
        {
            if (id is not { } itemId || await items.GetAsync(itemId, ct) is not { } item) continue;
            if (game.IsFinished && game.StakesTaken && game.WinnerId is { } winner && item.OwnerId != winner)
            {
                if (await users.GetAsync(item.OwnerId, ct) is { } loser) InventoryService.ClearEquipped(loser, item.Id);
                item.GiveTo(winner);
            }
            else item.Unlock();
        }
        game.MarkItemsSettled();
    }

    private async Task<InventoryItem> OwnedStakeItemAsync(UserId owner, Guid itemId, CancellationToken ct)
    {
        var item = await items.GetAsync(itemId, ct) ?? throw new DomainException("Vi hittar inte det föremålet.");
        if (item.OwnerId != owner) throw new DomainException("Det föremålet ligger inte hos dig.");
        if (!item.IsOpen) throw new DomainException("Öppna det först, så får du se vad det är.");
        if (item.IsLocked) throw new DomainException("Föremålet är redan med i ett spel.");
        return item;
    }

    private async Task NotifyFinishedAsync(PoolGame game, CancellationToken ct)
    {
        foreach (var player in new[] { game.PlayerOneId, game.PlayerTwoId })
        {
            if (player == PoolBot.BotId) continue;
            var other = (await users.GetAsync(game.OpponentOf(player), ct))?.DisplayName ?? "Någon";
            await notifications.NotifyAsync(player, NotificationKind.System, $"Biljard mot {other}: {ResultText(game, player)}",
                StakeSummary(game, player),
                $"/pool/{game.Id}", ct);
        }
    }

    private static string StakeSummary(PoolGame game, UserId player)
    {
        var parts = new List<string>();
        if (game.Stake > 0) parts.Add(game.WinnerId == player ? $"Du vann {game.Stake * 2} mynt" : $"Du förlorade {game.Stake} mynt");
        if (game.ChallengerItemId is not null) parts.Add(game.WinnerId == player ? "du fick föremålen" : "du förlorade ditt föremål");
        return parts.Count == 0 ? "" : string.Join(", ", parts) + ".";
    }

    public static string VariantName(PoolVariant variant) => variant == PoolVariant.NineBall ? "9-ball" : "8-ball";

    /// <summary>For example "du vann (åttan)" or "du förlorade (tiden tog slut)".</summary>
    public static string ResultText(PoolGame game, UserId viewer)
    {
        var how = game.End switch
        {
            PoolEnd.EightBall => "åttan",
            PoolEnd.EightBallFoul => "åttan lades fel",
            PoolEnd.NineBall => "nian",
            PoolEnd.Forfeit => "tiden tog slut",
            PoolEnd.Resignation => "uppgivet",
            _ => "",
        };
        var what = game.WinnerId == viewer ? "du vann" : "du förlorade";
        return how.Length == 0 ? what : $"{what} ({how})";
    }

    private async Task<PoolGameView> ViewAsync(PoolGame game, UserId viewer, DateTimeOffset now, CancellationToken ct)
    {
        var people = (await users.GetManyAsync([game.PlayerOneId, game.PlayerTwoId], ct)).ToDictionary(u => u.Id);
        PoolPlayer Player(UserId id) => new(
            people.TryGetValue(id, out var u) ? UserSummary.From(u, now) : new UserSummary(id, "Okänd"),
            id == viewer, id == viewer || hub.IsOnline(id), game.GroupOf(id), game.RemainingFor(id), people.TryGetValue(id, out var p) ? p.Coins : 0);

        var loadouts = await inventory.LoadoutsAsync([game.PlayerOneId, game.PlayerTwoId], ct);
        async Task<PoolStakeItem?> Stake(Guid? id, bool mine) => id is { } i && await items.GetAsync(i, ct) is { IsOpen: true } item
            ? new PoolStakeItem(item.Name, item.Kind.Emoji, item.BarName, item.Wear, item.Float, item.Value, mine, InspectModel.From(item)) : null;
        var myItem = await Stake(game.ItemOf(viewer), true);
        var theirItem = await Stake(game.ItemOf(game.OpponentOf(viewer)), false);
        var balls = game.CurrentBalls;
        var myTurn = game.TurnId == viewer;
        return new PoolGameView(game.Id, game.Status, game.Variant, game.Stake, game.StakesTaken, game.ShotClock.Label, game.ShotClock.IsLive,
            game.ChallengerId == viewer, game.InviteExpiresAt, balls.X, balls.Y, balls.Potted, game.ShotCount, game.LastShot, game.LastShotBy,
            game.LastShotPotted.Length == 0 ? [] : game.LastShotPotted.Split(',').Select(int.Parse).ToList(), game.LastShotFoul,
            myTurn, myTurn ? game.BallInHand : BallInHand.None, game.TurnEndsAt, now,
            Player(viewer) with { Cue = loadouts.GetValueOrDefault(viewer, Loadout.Plain).Cue },
            Player(game.OpponentOf(viewer)) with { Cue = loadouts.GetValueOrDefault(game.OpponentOf(viewer), Loadout.Plain).Cue },
            game.TableBroken, game.IsFinished ? ResultText(game, viewer) : null,
            loadouts.GetValueOrDefault(viewer, Loadout.Plain).Felt, myItem, theirItem,
            WantsStakeItem: game.Status == PoolStatus.Invited && game.ChallengerItemId is not null && game.ChallengerId != viewer,
            MustCallPocket: myTurn && game.MustCallPocket(viewer), ShotSeconds: game.ShotSeconds, VersusBot: game.VersusBot);
    }
}
