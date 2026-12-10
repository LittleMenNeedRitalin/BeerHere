using BeerHere.Application.Fun;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class ImposterTests
{
    [Fact]
    public void Every_group_of_words_has_enough_words_and_no_word_twice()
    {
        Assert.True(ImposterWords.Categories.Count >= 8);
        foreach (var (name, words) in ImposterWords.Categories)
        {
            Assert.True(words.Length >= 20, name);
            Assert.Equal(words.Length, words.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(6, 2)]
    [InlineData(12, 4)]
    public void A_deal_has_the_right_number_of_imposters_among_the_players_and_a_word_of_the_category(int players, int imposters)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var deal = ImposterDeal.Create(players, imposters, "Djur", new Random(seed));
            Assert.Equal(imposters, deal.Imposters.Count);
            Assert.All(deal.Imposters, i => Assert.InRange(i, 0, players - 1));
            Assert.InRange(deal.Starter, 0, players - 1);
            Assert.Equal("Djur", deal.Category);
            Assert.Contains(deal.Word, ImposterWords.Categories["Djur"]);
        }
    }

    [Fact]
    public void Too_few_or_too_many_players_or_imposters_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ImposterDeal.Create(2, 1, null, new Random(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImposterDeal.Create(13, 1, null, new Random(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImposterDeal.Create(5, 0, null, new Random(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ImposterDeal.Create(5, 2, null, new Random(1)));   // one is the most for a group of five
    }

    [Fact]
    public void A_word_used_a_moment_ago_is_not_dealt_again_and_no_category_means_any()
    {
        var recent = ImposterWords.Categories["Mat"].Take(ImposterWords.Categories["Mat"].Length - 1).ToList();
        for (var seed = 0; seed < 30; seed++)
            Assert.Equal(ImposterWords.Categories["Mat"][^1], ImposterDeal.Create(4, 1, "Mat", new Random(seed), recent).Word);

        var categories = Enumerable.Range(0, 80).Select(s => ImposterDeal.Create(4, 1, null, new Random(s)).Category).Distinct().Count();
        Assert.True(categories > 3);
    }
}
