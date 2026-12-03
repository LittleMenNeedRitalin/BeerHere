using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Xunit;

namespace BeerHere.Domain.Tests;

public class BarDropTests
{
    private static readonly DateTimeOffset Wed = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_bars_drop_level_is_the_same_all_week_and_for_everyone()
    {
        for (var i = 0; i < 50; i++)
        {
            var bar = $"osm:node/{i}";
            var level = BarDrops.LevelFor(bar, Wed);
            Assert.Equal(level, BarDrops.LevelFor(bar, Wed.AddDays(1)));    // Thursday
            Assert.Equal(level, BarDrops.LevelFor(bar, Wed.AddDays(3)));    // Saturday
        }
    }

    [Fact]
    public void A_few_bars_are_hot_and_a_few_more_are_warm_and_it_changes_from_week_to_week()
    {
        var levels = Enumerable.Range(0, 5000).Select(i => BarDrops.LevelFor($"osm:node/{i}", Wed)).ToList();
        Assert.InRange(levels.Count(l => l == 2) / 5000.0, 0.025, 0.055);    // about 4 %
        Assert.InRange(levels.Count(l => l == 1) / 5000.0, 0.08, 0.12);      // about 10 %

        var nextWeek = Enumerable.Range(0, 5000).Select(i => BarDrops.LevelFor($"osm:node/{i}", Wed.AddDays(7))).ToList();
        Assert.True(levels.Zip(nextWeek).Count(p => p.First != p.Second) > 300, "the hot bars should move on every week");
    }

    [Fact]
    public void The_drop_week_ends_on_monday_night_swedish_time()
    {
        var ends = BarDrops.WeekEnds(Wed);                                   // Wednesday 2 December 2026
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 23, 0, 0, TimeSpan.Zero), ends);   // Monday 7 December 00:00 in Sweden (UTC+1)
        Assert.True(ends > Wed && ends < Wed.AddDays(7));
    }

    [Fact]
    public void A_hot_drop_gives_cleaner_finds_than_a_normal_one()
    {
        var random = new Random(7);
        double Average(int tries) => Enumerable.Range(0, 50_000).Average(_ => WearTiers.Roll(random, tries));

        var normal = Average(BarDrops.TriesFor(0));
        var warm = Average(BarDrops.TriesFor(1));
        var hot = Average(BarDrops.TriesFor(2));
        Assert.True(hot < warm && warm < normal, $"{hot} < {warm} < {normal}");
        Assert.InRange(normal, 0.48, 0.52);
        Assert.InRange(hot, 0.18, 0.22);     // the best of four averages 0.2

        var factoryNew = Enumerable.Range(0, 50_000).Count(_ => WearTiers.FromFloat(WearTiers.Roll(random, 4)) == Wear.FactoryNew) / 50_000.0;
        Assert.InRange(factoryNew, 0.22, 0.28);    // 1 - 0.93^4, about a quarter instead of 7 %
    }

    [Fact]
    public void Every_bar_has_something_for_the_pool_table()
    {
        for (var i = 0; i < 200; i++)
            Assert.Contains(BarItems.ForBar($"osm:node/{i}", "Bar"), item => BarItems.IsCosmetic(item.Kind.Key));
    }
}

public class ItemLookTests
{
    [Fact]
    public void A_cue_and_a_cloth_look_the_same_every_time_and_depend_on_the_bar()
    {
        Assert.Equal(ItemLooks.Cue("osm:node/1", 0.1), ItemLooks.Cue("osm:node/1", 0.1));
        var looks = Enumerable.Range(0, 60).Select(i => ItemLooks.Cue($"osm:node/{i}", 0.5).Body + ItemLooks.Cue($"osm:node/{i}", 0.5).Accent).Distinct().Count();
        Assert.True(looks >= 8, $"only {looks} different cues in 60 bars");
        var cloths = Enumerable.Range(0, 60).Select(i => ItemLooks.Felt($"osm:node/{i}", 0.5).Centre).Distinct().Count();
        Assert.True(cloths >= 6, $"only {cloths} different cloths in 60 bars");
    }

    [Fact]
    public void The_finish_follows_the_wear()
    {
        Assert.Equal((int)Wear.FactoryNew, ItemLooks.Cue("x", 0.01).Tier);
        Assert.Equal((int)Wear.BattleScarred, ItemLooks.Felt("x", 0.9).Tier);
    }
}

public class ItemLockTests
{
    private static InventoryItem Opened(UserId owner)
    {
        var item = InventoryItem.Find(owner, new BarItem("osm:node/1", "Pelikan", BarItems.Find("ko")!), 0.03, DateTimeOffset.UnixEpoch);
        item.Open(DateTimeOffset.UnixEpoch);
        return item;
    }

    [Fact]
    public void An_item_can_only_be_put_up_once_and_only_when_opened()
    {
        var owner = UserId.New();
        var closed = InventoryItem.Find(owner, new BarItem("x", "Bar", BarItems.Find("ko")!), 0.5, DateTimeOffset.UnixEpoch);
        Assert.Throws<DomainException>(() => closed.LockFor(Guid.NewGuid()));

        var item = Opened(owner);
        item.LockFor(Guid.NewGuid());
        Assert.True(item.IsLocked);
        Assert.Throws<DomainException>(() => item.LockFor(Guid.NewGuid()));
        item.Unlock();
        Assert.False(item.IsLocked);
    }

    [Fact]
    public void Giving_an_item_away_changes_the_owner_and_unlocks_it()
    {
        var (anna, bosse) = (UserId.New(), UserId.New());
        var item = Opened(anna);
        item.LockFor(Guid.NewGuid());
        item.GiveTo(bosse);

        Assert.Equal(bosse, item.OwnerId);
        Assert.False(item.IsLocked);
    }
}

public class ItemTradeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private readonly UserId _anna = UserId.New();
    private readonly UserId _bosse = UserId.New();

    [Fact]
    public void An_offer_can_ask_for_something_back_or_be_a_gift()
    {
        var swap = ItemTrade.Offer(_anna, _bosse, [Guid.NewGuid()], [Guid.NewGuid()], T0);
        var gift = ItemTrade.Offer(_anna, _bosse, [Guid.NewGuid()], [], T0);

        Assert.False(swap.IsGift);
        Assert.True(gift.IsGift);
        Assert.Single(swap.OfferedIds);
        Assert.Single(swap.RequestedIds);
    }

    [Fact]
    public void An_offer_must_give_something_and_not_too_much_and_not_the_same_item_twice()
    {
        var id = Guid.NewGuid();
        Assert.Throws<DomainException>(() => ItemTrade.Offer(_anna, _anna, [id], [], T0));
        Assert.Throws<DomainException>(() => ItemTrade.Offer(_anna, _bosse, [], [id], T0));
        Assert.Throws<DomainException>(() => ItemTrade.Offer(_anna, _bosse, [id, id], [], T0));
        Assert.Throws<DomainException>(() => ItemTrade.Offer(_anna, _bosse, Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList(), [], T0));
    }

    [Fact]
    public void Only_the_receiver_answers_only_the_sender_withdraws_and_an_old_offer_expires()
    {
        var trade = ItemTrade.Offer(_anna, _bosse, [Guid.NewGuid()], [], T0);

        Assert.Throws<DomainException>(() => trade.Accept(_anna, T0));
        Assert.Throws<DomainException>(() => trade.Cancel(_bosse, T0));
        Assert.Throws<DomainException>(() => trade.Accept(_bosse, T0 + ItemTrade.Lifetime.Add(TimeSpan.FromMinutes(1))));

        trade.Expire(T0 + ItemTrade.Lifetime.Add(TimeSpan.FromMinutes(1)));
        Assert.Equal(TradeStatus.Cancelled, trade.Status);
        Assert.Throws<DomainException>(() => trade.Accept(_bosse, T0));   // it is over
    }

    [Fact]
    public void An_answered_offer_cannot_be_answered_again()
    {
        var trade = ItemTrade.Offer(_anna, _bosse, [Guid.NewGuid()], [], T0);
        trade.Accept(_bosse, T0);
        Assert.Throws<DomainException>(() => trade.Decline(_bosse, T0));
        Assert.Throws<DomainException>(() => trade.Cancel(_anna, T0));
    }
}
