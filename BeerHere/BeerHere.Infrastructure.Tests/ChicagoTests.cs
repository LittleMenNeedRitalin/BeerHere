using System.Text.Json;
using BeerHere.Domain.Cards;
using BeerHere.Domain.SharedKernel;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class ChicagoTests
{
    private static IReadOnlyList<Card> Hand(params string[] codes) => codes.Select(Card.Parse).ToList();

    [Theory]
    [InlineData("HA,D5,S9,C3,H7", PokerRank.HighCard, 0)]
    [InlineData("HA,DA,S9,C3,H7", PokerRank.Pair, 1)]
    [InlineData("HA,DA,S9,C9,H7", PokerRank.TwoPair, 2)]
    [InlineData("HA,DA,SA,C3,H7", PokerRank.ThreeOfAKind, 3)]
    [InlineData("H5,D6,S7,C8,H9", PokerRank.Straight, 4)]
    [InlineData("HA,D2,S3,C4,H5", PokerRank.Straight, 4)]                     // the ace can be low
    [InlineData("H2,H6,H9,HJ,HK", PokerRank.Flush, 5)]
    [InlineData("HA,DA,SA,C3,H3", PokerRank.FullHouse, 6)]
    [InlineData("HA,DA,SA,CA,H3", PokerRank.FourOfAKind, 8)]
    [InlineData("H5,H6,H7,H8,H9", PokerRank.StraightFlush, 10)]
    [InlineData("H10,HJ,HQ,HK,HA", PokerRank.RoyalFlush, 52)]
    [InlineData("HQ,HK,HA,D2,D3", PokerRank.HighCard, 0)]                      // the ace does not go round the corner
    public void A_hand_is_worth_what_the_rules_say(string cards, PokerRank rank, int points)
    {
        var hand = Hand(cards.Split(','));
        Assert.Equal(rank, PokerHand.Rank(hand));
        Assert.Equal(points, PokerHand.Points(rank));
    }

    [Fact]
    public void Cards_are_written_and_read_the_same_way_and_a_deck_has_fifty_two()
    {
        Assert.Equal(52, Card.Deck().Select(c => c.ToString()).Distinct().Count());
        foreach (var c in Card.Deck()) Assert.Equal(c, Card.Parse(c.ToString()));
        Assert.Throws<DomainException>(() => Card.Parse("X5"));
        Assert.Throws<DomainException>(() => Card.Parse("H1"));
    }

    private static ChicagoGame NewGame(int players, int seed = 1) => ChicagoGame.Start(Enumerable.Range(0, players).Select(_ => Guid.NewGuid()).ToList(), new Random(seed));

    /// <summary>Everyone keeps their cards in all three exchanges.</summary>
    private static void ExchangeAll(ChicagoGame g)
    {
        for (var round = 0; round < ChicagoGame.Exchanges; round++) for (var s = 0; s < g.Count; s++) g.Exchange(s, []);
    }

    private static void PlayThrough(ChicagoGame g, Func<int, bool>? chicago = null)
    {
        ExchangeAll(g);
        for (var s = 0; s < g.Count; s++) g.Announce(s, chicago?.Invoke(s) ?? false);
        while (g.Phase == ChicagoPhase.Play) g.Play(g.Turn, g.LegalCards(g.Turn)[0]);
    }

    [Fact]
    public void A_round_is_dealt_with_five_cards_each_and_a_full_deck_in_all()
    {
        var g = NewGame(4);
        Assert.All(g.Hands, h => Assert.Equal(5, h.Count));
        Assert.Equal(52, g.Hands.Sum(h => h.Count) + g.Deck.Count);
        Assert.Equal(52, g.Hands.SelectMany(h => h).Concat(g.Deck).Distinct().Count());
        Assert.Equal(1, g.ExchangeNo);
        Assert.Equal(ChicagoPhase.Exchange, g.Phase);
    }

    [Fact]
    public void Everyone_swaps_three_times_and_only_cards_they_hold()
    {
        var g = NewGame(3);
        var mine = g.Hands[0].ToList();
        Assert.Throws<DomainException>(() => g.Exchange(0, ["S2", "S2"]));
        var swap = mine.Take(3).ToList();
        g.Exchange(0, swap);
        Assert.Equal(5, g.Hands[0].Count);
        Assert.All(swap, c => Assert.DoesNotContain(c, g.Hands[0]));                      // the swapped cards are gone from the hand
        Assert.Throws<DomainException>(() => g.Exchange(0, []));                          // only once in each exchange
        Assert.Throws<DomainException>(() => g.Announce(1, false));                       // not yet
        g.Exchange(1, []); g.Exchange(2, []);

        Assert.Equal(ChicagoPhase.Exchange, g.Phase);                                     // that was the first of three
        Assert.Equal(2, g.ExchangeNo);
        g.Exchange(0, []); g.Exchange(1, []); g.Exchange(2, []);
        Assert.Equal(3, g.ExchangeNo);
        for (var s = 0; s < 3; s++) g.Exchange(s, []);
        Assert.Equal(ChicagoPhase.Announce, g.Phase);                                     // and now it is time to say Chicago
        Assert.Equal(52, g.Hands.Sum(h => h.Count) + g.Deck.Count + g.Discards.Count);   // no card is lost
    }

    [Fact]
    public void Swapping_everything_every_time_never_runs_out_of_cards_because_the_swapped_ones_are_shuffled_back()
    {
        foreach (var players in new[] { 2, 3, 4, 5 })
        {
            var g = NewGame(players, seed: players);
            var random = new Random(players);
            for (var round = 0; round < ChicagoGame.Exchanges; round++)
                for (var s = 0; s < players; s++)
                {
                    g.Exchange(s, g.Hands[s].ToList(), random);
                    Assert.Equal(5, g.Hands[s].Count);
                    Assert.Equal(52, g.Hands.Sum(h => h.Count) + g.Deck.Count + g.Discards.Count);
                    Assert.Equal(52, g.Hands.SelectMany(h => h).Concat(g.Deck).Concat(g.Discards).Distinct().Count());
                }
            Assert.Equal(ChicagoPhase.Announce, g.Phase);
        }
    }

    [Fact]
    public void Whoever_says_Chicago_leads_the_first_trick()
    {
        var g = NewGame(4, seed: 3);
        ExchangeAll(g);
        var caller = (g.Dealer + 3) % 4;                                                  // the last seat from the dealer's left
        for (var s = 0; s < 4; s++) g.Announce(s, s == caller);
        Assert.Equal(caller, g.Turn);
        Assert.Equal(caller, g.Leader);
    }

    [Fact]
    public void With_two_Chicago_calls_the_first_from_the_dealers_left_leads()
    {
        var g = NewGame(4, seed: 3);
        ExchangeAll(g);
        var early = (g.Dealer + 2) % 4; var late = (g.Dealer + 4) % 4;
        for (var s = 0; s < 4; s++) g.Announce(s, s == early || s == late);
        Assert.Equal(early, g.Turn);
    }

    [Fact]
    public void The_tricks_follow_the_suit_and_the_round_ends_after_five()
    {
        var g = NewGame(3, seed: 7);
        ExchangeAll(g);
        for (var s = 0; s < 3; s++) g.Announce(s, false);
        Assert.Equal(ChicagoPhase.Play, g.Phase);
        Assert.Equal((g.Dealer + 1) % 3, g.Turn);

        var leader = g.Turn;
        g.Play(leader, g.LegalCards(leader)[0]);
        var next = g.Turn;
        var ledSuit = Card.Parse(g.Trick[leader]!).Suit;
        if (g.Hands[next].Any(c => Card.Parse(c).Suit == ledSuit))
        {
            var off = g.Hands[next].First(c => Card.Parse(c).Suit != ledSuit && g.Hands[next].Any(x => Card.Parse(x).Suit == ledSuit));
            Assert.Throws<DomainException>(() => g.Play(next, off));                      // must follow suit
        }
        Assert.Throws<DomainException>(() => g.Play((next + 1) % 3, "S2"));               // not your turn

        while (g.Phase == ChicagoPhase.Play) g.Play(g.Turn, g.LegalCards(g.Turn)[0]);
        Assert.Equal(5, g.TricksWon.Sum());
        Assert.NotEqual(ChicagoPhase.Play, g.Phase);
        Assert.Contains(g.RoundLog, l => l.Contains("sista sticket"));
        Assert.True(g.Scores.Sum() >= 5);                                                  // at least the last trick was scored
    }

    [Fact]
    public void A_chicago_that_fails_takes_fifteen_off_and_one_that_holds_gives_fifteen()
    {
        // everybody announces: only one can take all five tricks, the others fail
        var g = NewGame(3, seed: 3);
        PlayThrough(g, _ => true);
        var failed = Enumerable.Range(0, 3).Count(s => g.TricksWon[s] < 5);
        var made = Enumerable.Range(0, 3).Count(s => g.TricksWon[s] == 5);
        Assert.Equal(3, failed + made);
        Assert.Equal(failed, g.RoundLog.Count(l => l.EndsWith("|-15|Chicago")));
        Assert.Equal(made, g.RoundLog.Count(l => l.EndsWith("|15|Chicago")));
    }

    [Fact]
    public void The_game_goes_on_until_someone_reaches_fifty_two_and_then_has_a_winner()
    {
        var g = NewGame(2, seed: 11);
        var rounds = 0;
        var random = new Random(5);
        while (g.Phase != ChicagoPhase.Finished && rounds++ < 200)
        {
            PlayThrough(g);
            if (g.Phase == ChicagoPhase.RoundOver) g.NextRound(random);
        }
        Assert.Equal(ChicagoPhase.Finished, g.Phase);
        var winner = Assert.IsType<int>(g.WinnerSeat);
        Assert.True(g.Scores[winner] >= ChicagoGame.Target);
        Assert.Equal(g.Scores.Max(), g.Scores[winner]);
        Assert.Throws<DomainException>(() => g.NextRound(random));
    }

    [Fact]
    public void The_dealer_moves_on_each_round_and_the_whole_game_survives_being_saved_as_json()
    {
        var g = NewGame(4, seed: 2);
        var dealer = g.Dealer;
        PlayThrough(g);
        if (g.Phase == ChicagoPhase.RoundOver) { g.NextRound(new Random(1)); Assert.Equal((dealer + 1) % 4, g.Dealer); Assert.Equal(2, g.Round); }

        var copy = JsonSerializer.Deserialize<ChicagoGame>(JsonSerializer.Serialize(g))!;
        Assert.Equal(g.Scores, copy.Scores);
        Assert.Equal(g.Hands.SelectMany(h => h), copy.Hands.SelectMany(h => h));
        Assert.Equal(g.Phase, copy.Phase);
        Assert.Equal(g.Deck, copy.Deck);
    }

    [Fact]
    public void Two_to_five_different_players_only()
    {
        Assert.Throws<DomainException>(() => ChicagoGame.Start([Guid.NewGuid()], new Random(1)));
        Assert.Throws<DomainException>(() => ChicagoGame.Start(Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList(), new Random(1)));
        var same = Guid.NewGuid();
        Assert.Throws<DomainException>(() => ChicagoGame.Start([same, same], new Random(1)));
        Assert.Equal(5, NewGame(5).Count);
    }
}
