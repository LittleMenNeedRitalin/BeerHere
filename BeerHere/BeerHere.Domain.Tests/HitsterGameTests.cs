using System.Text.Json;
using BeerHere.Domain.Hitster;
using BeerHere.Domain.SharedKernel;
using Xunit;

namespace BeerHere.Domain.Tests;

public class HitsterGameTests
{
    private static HitsterCard Song(int year, string? artist = null, string? title = null) => new($"k{year}-{artist}{title}", artist ?? $"Artist {year}", title ?? $"Låt {year}", year, null);

    private static List<HitsterCard> Songs(int count) => Enumerable.Range(0, count).Select(i => Song(1950 + i)).ToList();

    private static List<Guid> Players(int n) => Enumerable.Range(0, n).Select(_ => Guid.NewGuid()).ToList();

    /// <summary>A game where seat 0 is on turn with 1980 and 2000 on the timeline and a song from <paramref name="year"/> to place. Seats 1 and 2 have tokens.</summary>
    private static HitsterGame Game(int year, int players = 3)
    {
        var g = HitsterGame.Start(Players(players), Songs(80), 0, new Random(1));
        g.Turn = 0;
        g.Timelines[0] = [Song(1980), Song(2000)];
        g.Current = Song(year, "Rätt Artist", "Rätt Låt");
        g.Phase = HitsterPhase.Place;
        return g;
    }

    [Fact]
    public void Everyone_starts_with_one_song_and_three_tokens_and_a_song_is_ready_to_place()
    {
        var g = HitsterGame.Start(Players(4), Songs(80), 2, new Random(7));
        Assert.All(g.Timelines, t => Assert.Single(t));
        Assert.All(g.Tokens, t => Assert.Equal(HitsterGame.StartTokens, t));
        Assert.NotNull(g.Current);
        Assert.Equal(HitsterPhase.Place, g.Phase);
        Assert.Equal(2, g.DjSeat);
        // no song is on two places at once
        var all = g.Timelines.SelectMany(t => t).Append(g.Current!).Concat(g.Deck).Select(c => c.Key).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void A_game_needs_enough_songs_and_two_to_eight_players()
    {
        Assert.Throws<DomainException>(() => HitsterGame.Start(Players(1), Songs(80), 0, new Random(1)));
        Assert.Throws<DomainException>(() => HitsterGame.Start(Players(9), Songs(200), 0, new Random(1)));
        Assert.Throws<DomainException>(() => HitsterGame.Start(Players(4), Songs(20), 0, new Random(1)));
    }

    [Theory]
    [InlineData(1970, 0, true)]
    [InlineData(1970, 1, false)]
    [InlineData(1990, 1, true)]
    [InlineData(1990, 0, false)]
    [InlineData(1990, 2, false)]
    [InlineData(2010, 2, true)]
    [InlineData(1980, 0, true)]     // the same year may stand on either side
    [InlineData(1980, 1, true)]
    [InlineData(2000, 1, true)]
    [InlineData(2000, 2, true)]
    public void A_song_fits_where_the_years_around_it_allow(int year, int slot, bool fits)
    {
        var timeline = new List<HitsterCard> { Song(1980), Song(2000) };
        Assert.Equal(fits, HitsterGame.Fits(timeline, slot, year));
    }

    [Fact]
    public void A_right_placement_keeps_the_song_and_the_challengers_lose_their_token()
    {
        var g = Game(1990);
        g.Place(0, 1, false);
        Assert.Equal(HitsterPhase.Challenge, g.Phase);
        g.Challenge(1, 0);
        g.Pass(2);
        Assert.Equal(HitsterPhase.Reveal, g.Phase);
        Assert.Equal([1980, 1990, 2000], g.Timelines[0].Select(c => c.Year));
        Assert.Equal(0, g.Last!.WinnerSeat);
        Assert.True(g.Last.ActiveCorrect);
        Assert.Equal(2, g.Tokens[1]);
        Assert.Equal(3, g.Tokens[2]);
    }

    [Fact]
    public void A_wrong_placement_gives_the_song_to_the_first_challenger_in_turn_order_who_was_right()
    {
        var g = Game(1990);
        g.Place(0, 0, false);                 // wrong
        g.Challenge(2, 1);                    // right, but sits after seat 1
        g.Challenge(1, 2);                    // wrong
        Assert.Equal(HitsterPhase.Reveal, g.Phase);
        Assert.Equal(2, g.Last!.WinnerSeat);
        Assert.Equal(2, g.Timelines[2].Count);                         // the start song and the stolen one
        Assert.Contains(g.Timelines[2], c => c.Year == 1990);
        Assert.Equal(2, g.Timelines[0].Count);                         // the player on turn got nothing
    }

    [Fact]
    public void When_two_challengers_are_right_the_one_closest_after_the_player_on_turn_wins()
    {
        var g = Game(1980, 4);
        g.Place(0, 2, false);                 // 1980 after 2000: wrong
        g.Challenge(3, 1);                    // right
        g.Challenge(1, 0);                    // right too (the same year may stand either side)
        g.Pass(2);
        Assert.Equal(1, g.Last!.WinnerSeat);
    }

    [Fact]
    public void When_nobody_is_right_the_song_is_dropped()
    {
        var g = Game(1990);
        g.Place(0, 0, false);
        g.Challenge(1, 2);
        g.Pass(2);
        Assert.Null(g.Last!.WinnerSeat);
        Assert.Equal(2, g.Timelines[0].Count);
        Assert.All(new[] { 1, 2 }, s => Assert.True(g.Timelines[s].Count <= 2));
        Assert.Equal(HitsterPhase.Reveal, g.Phase);
    }

    [Fact]
    public void Challenges_must_be_a_new_place_and_cost_a_token_and_can_only_be_made_once()
    {
        var g = Game(1990);
        g.Place(0, 0, false);
        Assert.Throws<DomainException>(() => g.Challenge(0, 1));      // not yourself
        Assert.Throws<DomainException>(() => g.Challenge(1, 0));      // the place already chosen
        Assert.Throws<DomainException>(() => g.Challenge(1, 9));      // no such place
        g.Challenge(1, 1);
        Assert.Throws<DomainException>(() => g.Challenge(1, 2));      // once
        Assert.Throws<DomainException>(() => g.Challenge(2, 1));      // somebody took that place
        Assert.Equal(2, g.Tokens[1]);
    }

    [Fact]
    public void Nobody_to_wait_for_when_nobody_has_a_token_and_the_year_is_shown_at_once()
    {
        var g = Game(1990);
        g.Tokens[1] = 0; g.Tokens[2] = 0;
        g.Place(0, 1, false);
        Assert.Equal(HitsterPhase.Reveal, g.Phase);
        Assert.Equal(0, g.Last!.WinnerSeat);
    }

    [Fact]
    public void The_player_on_turn_or_the_dj_can_close_the_challenges_but_nobody_else()
    {
        var g = Game(1990);
        g.DjSeat = 1;
        g.Place(0, 1, false);
        Assert.Throws<DomainException>(() => g.CloseChallenges(2));
        g.CloseChallenges(1);
        Assert.Equal(HitsterPhase.Reveal, g.Phase);
    }

    [Fact]
    public void A_token_buys_another_song_on_your_turn_and_three_buy_a_song_in_the_right_place()
    {
        var g = Game(1990);
        var first = g.Current;
        g.Skip(0);
        Assert.Equal(2, g.Tokens[0]);
        Assert.NotEqual(first, g.Current);
        Assert.Equal(HitsterPhase.Place, g.Phase);

        var deck = g.Deck.Count;
        Assert.Throws<DomainException>(() => g.Buy(0));               // only two tokens left
        g.Tokens[0] = 3;
        g.Buy(0);
        Assert.Equal(0, g.Tokens[0]);
        Assert.Equal(3, g.Timelines[0].Count);
        Assert.Equal(g.Timelines[0].Select(c => c.Year).OrderBy(y => y), g.Timelines[0].Select(c => c.Year));
        Assert.Equal(deck - 1, g.Deck.Count);
        Assert.Throws<DomainException>(() => g.Skip(1));              // not your turn
        Assert.Throws<DomainException>(() => g.Buy(2));
    }

    [Fact]
    public void Naming_artist_and_title_gives_a_token()
    {
        var g = Game(1990);
        g.Tokens[1] = 0; g.Tokens[2] = 0;
        g.Place(0, 1, true);
        Assert.Equal(4, g.Tokens[0]);
        Assert.True(g.Last!.BonusToken);
    }

    [Fact]
    public void The_next_turn_goes_to_the_next_seat_with_a_new_song_and_asking_twice_does_nothing()
    {
        var g = Game(1990);
        g.Tokens[1] = 0; g.Tokens[2] = 0;
        g.Place(0, 1, false);
        g.Next();
        Assert.Equal(1, g.Turn);
        Assert.Equal(HitsterPhase.Place, g.Phase);
        var current = g.Current;
        g.Next();
        Assert.Equal(1, g.Turn);
        Assert.Same(current, g.Current);
        Assert.Throws<DomainException>(() => g.Place(0, 0, false));   // not your turn any more
    }

    [Fact]
    public void The_first_to_ten_songs_wins_also_by_stealing()
    {
        var g = Game(1990);
        g.Timelines[1] = [.. Enumerable.Range(0, 9).Select(i => Song(1960 + i))];
        g.Place(0, 0, false);                                         // wrong
        g.Challenge(1, 1);                                            // right: the tenth song
        g.Pass(2);
        Assert.Equal(HitsterPhase.Finished, g.Phase);
        Assert.Equal(1, g.WinnerSeat);
        Assert.Throws<DomainException>(() => g.Skip(0));
    }

    [Fact]
    public void Buying_the_tenth_song_wins_too()
    {
        var g = Game(1990);
        g.Timelines[0] = [.. Enumerable.Range(0, 9).Select(i => Song(1960 + i))];
        g.Tokens[0] = 3;
        g.Buy(0);
        Assert.Equal(HitsterPhase.Finished, g.Phase);
        Assert.Equal(0, g.WinnerSeat);
    }

    [Fact]
    public void When_the_songs_run_out_whoever_has_most_wins()
    {
        var g = Game(1990);
        g.Tokens[1] = 0; g.Tokens[2] = 0;
        g.Deck.Clear();
        g.Place(0, 1, false);
        g.Next();
        Assert.Equal(HitsterPhase.Finished, g.Phase);
        Assert.Equal(0, g.WinnerSeat);
    }

    [Fact]
    public void The_game_survives_being_saved_as_json_between_moves()
    {
        var g = Game(1990);
        g.Place(0, 1, false);
        g.Challenge(1, 0);
        var copy = JsonSerializer.Deserialize<HitsterGame>(JsonSerializer.Serialize(g))!;
        Assert.Equal(g.Phase, copy.Phase);
        Assert.Equal(g.Current, copy.Current);
        Assert.Equal(g.Tokens, copy.Tokens);
        copy.Pass(2);
        Assert.Equal(HitsterPhase.Reveal, copy.Phase);
        Assert.Equal(g.Timelines[0].Select(c => c.Year), copy.Timelines[0].Select(c => c.Year).Where(y => y != 1990));
    }

    [Theory]
    [InlineData("the police", "The Police", true)]
    [InlineData("police", "The Police", true)]
    [InlineData("POLICE!", "The Police", true)]
    [InlineData("Sinead O'Connor", "Sinéad O'Connor", true)]
    [InlineData("message in a bottle", "Message in a Bottle", true)]
    [InlineData("Wake me up", "Wake Me Up Before You Go-Go", false)]
    [InlineData("love", "Love Story", false)]
    [InlineData("Wonderwall", "Wonderwall", true)]
    [InlineData("ms jackson", "Ms. Jackson", true)]
    [InlineData("", "Wonderwall", false)]
    [InlineData("Satisfaction", "(I Can't Get No) Satisfaction", true)]
    [InlineData("abba", "ABBA", true)]
    public void A_guess_of_artist_or_title_forgives_case_accents_and_brackets(string guess, string actual, bool matches)
    {
        Assert.Equal(matches, HitsterGuess.Matches(guess, actual));
    }

    [Fact]
    public void The_catalog_is_well_formed_with_no_duplicates_and_sensible_years()
    {
        var all = HitsterCatalog.All;
        Assert.True(all.Count > 300);
        Assert.Equal(all.Count, all.Select(s => s.Key).Distinct().Count());
        Assert.All(all, s => Assert.InRange(s.Year, 1950, 2025));
        // a good spread, so a timeline can grow in every direction
        foreach (var decade in new[] { 1960, 1970, 1980, 1990, 2000, 2010 }) Assert.True(all.Count(s => s.Year / 10 * 10 == decade) >= 25, $"few songs from the {decade}s");
    }

    [Theory]
    [InlineData("https://open.spotify.com/track/4PTG3Z6ehGkBFwjybzWkR8?si=abc", "4PTG3Z6ehGkBFwjybzWkR8")]
    [InlineData("spotify:track:4PTG3Z6ehGkBFwjybzWkR8", "4PTG3Z6ehGkBFwjybzWkR8")]
    [InlineData("4PTG3Z6ehGkBFwjybzWkR8", "4PTG3Z6ehGkBFwjybzWkR8")]
    [InlineData("https://open.spotify.com/playlist/37i9dQZF1DXcBWIGoYBM5M", null)]
    [InlineData("hej", null)]
    public void A_pasted_spotify_link_gives_the_track_id(string link, string? id) => Assert.Equal(id, SpotifyLink.ParseTrack(link));
}
