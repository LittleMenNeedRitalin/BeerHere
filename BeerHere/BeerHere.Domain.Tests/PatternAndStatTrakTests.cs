using BeerHere.Domain.Items;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Xunit;

namespace BeerHere.Domain.Tests;

public class PatternTierTests
{
    private static SkinData Skin(string name, SkinGrade grade) => new("id-" + name, name, "https://x/y", grade, "#fff", "Rifles");

    private static InventoryItem Item(string name, SkinGrade grade, int seed, double value = 0.05) =>
        InventoryItem.FindSkin(UserId.New(), "bar", "Bar", Skin(name, grade), value, seed, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("AK-47 | Case Hardened", 661, PatternTier.BlueGem)]     // the Scar
    [InlineData("AK-47 | Case Hardened", 670, PatternTier.BlueGem)]
    [InlineData("AK-47 | Case Hardened", 1, PatternTier.None)]
    [InlineData("AK-47 | Redline", 661, PatternTier.None)]               // the number only matters on a Case Hardened
    [InlineData("★ Karambit | Case Hardened", 387, PatternTier.BlueGem)]  // the famous blue gem
    [InlineData("★ Karambit | Case Hardened", 661, PatternTier.None)]
    [InlineData("★ Karambit | Fade", 387, PatternTier.None)]
    [InlineData("M4A4 | Case Hardened", 661, PatternTier.None)]
    public void Blue_gems_are_found_by_skin_and_pattern_number(string name, int seed, PatternTier expected) =>
        Assert.Equal(expected, PatternTiers.For(name, seed));

    [Fact]
    public void A_blue_gem_is_worth_eight_times_the_same_skin_with_a_plain_pattern()
    {
        var scar = Item("AK-47 | Case Hardened", SkinGrade.Classified, 661);
        var plain = Item("AK-47 | Case Hardened", SkinGrade.Classified, 2);

        Assert.Equal(PatternTier.BlueGem, scar.PatternTier);
        Assert.Equal(plain.Value * 8, scar.Value);
        Assert.Equal("Blue Gem 💎", PatternTiers.Label(scar.PatternTier));
        Assert.Null(PatternTiers.Label(plain.PatternTier));
    }

    [Fact]
    public void The_nice_patterns_of_a_skin_are_listed_and_other_skins_have_none()
    {
        Assert.Contains(661, PatternTiers.BlueGemsOf("AK-47 | Case Hardened"));
        Assert.Contains(387, PatternTiers.BlueGemsOf("★ Karambit | Case Hardened"));
        Assert.Empty(PatternTiers.BlueGemsOf("AK-47 | Redline"));
    }
}

public class StatTrakAndShowcaseTests
{
    private static InventoryItem Opened(string kind)
    {
        var item = InventoryItem.Find(UserId.New(), new BarItem("bar", "Pelikan", BarItems.Find(kind)!), 0.03, DateTimeOffset.UnixEpoch);
        item.Open(DateTimeOffset.UnixEpoch);
        return item;
    }

    [Fact]
    public void Only_a_cue_counts_wins()
    {
        var cue = Opened("ko");
        Assert.Null(cue.StatTrakWins);
        cue.CountWin();
        cue.CountWin();
        Assert.Equal(2, cue.StatTrakWins);

        var glass = Opened("glas");
        glass.CountWin();
        Assert.Null(glass.StatTrakWins);
    }

    [Fact]
    public void The_showcase_holds_three_items_and_no_more()
    {
        var user = User.Register(UserId.New(), "Anna", new DateOnly(1990, 1, 1), new DateOnly(2026, 12, 1));
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();

        user.SetShowcase(ids);
        Assert.Equal(ids, user.ShowcaseIds);
        Assert.Throws<DomainException>(() => user.SetShowcase(ids.Append(Guid.NewGuid())));
        user.SetShowcase([]);
        Assert.Empty(user.ShowcaseIds);
    }
}
