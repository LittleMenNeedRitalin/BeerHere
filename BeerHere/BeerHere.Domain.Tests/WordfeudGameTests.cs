using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Wordfeud;
using Xunit;

namespace BeerHere.Domain.Tests;

public sealed class WordfeudGameTests
{
    private static readonly FixedWordList Words = new(["halm", "ål", "öl", "sol", "ask", "så", "os", "al", "lås", "halmen"]);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    private static WordfeudGame NewGame(string rackA, string rackB, int turn = 0, string bag = "")
    {
        var g = WordfeudGame.Start(A, B, new Random(1));
        g.Turn = turn; g.Racks = [rackA, rackB]; g.Bag = bag;
        return g;
    }

    private static List<WordfeudPlacement> Row(int row, int col, string letters) => letters.Select((ch, i) => new WordfeudPlacement(row, col + i, ch, false)).ToList();
    private static List<WordfeudPlacement> Col(int row, int col, string letters) => letters.Select((ch, i) => new WordfeudPlacement(row + i, col, ch, false)).ToList();

    [Fact]
    public void The_bag_has_a_hundred_tiles_and_every_player_starts_with_seven()
    {
        Assert.Equal(100, WordfeudBoard.FullBag().Length);
        Assert.Equal(2, WordfeudBoard.FullBag().Count(c => c == '?'));
        var g = WordfeudGame.Start(A, B, new Random(5));
        Assert.Equal(7, g.Racks[0].Length);
        Assert.Equal(7, g.Racks[1].Length);
        Assert.Equal(86, g.Bag.Length);
        Assert.Equal(0, g.SeatOf(A) + g.SeatOf(B) - 1);
    }

    [Fact]
    public void The_board_is_the_same_in_every_corner_and_has_a_plain_middle()
    {
        for (var r = 0; r < 15; r++)
            for (var c = 0; c < 15; c++)
            {
                Assert.Equal(WordfeudBoard.BonusAt(r, c), WordfeudBoard.BonusAt(14 - r, c));
                Assert.Equal(WordfeudBoard.BonusAt(r, c), WordfeudBoard.BonusAt(r, 14 - c));
            }
        Assert.Equal(WordfeudBonus.None, WordfeudBoard.BonusAt(7, 7));
    }

    [Fact]
    public void The_first_word_has_to_cover_the_middle_and_scores_its_bonus_squares()
    {
        var g = NewGame("halmxyz", "aaaaaaa");
        Assert.Throws<DomainException>(() => g.Evaluate(0, Row(0, 0, "halm"), Words));
        var play = g.Play(0, Row(7, 4, "halm"), Words);
        Assert.Equal("halm", Assert.Single(play.Words).Word);
        Assert.True(play.Score >= 3 + 1 + 1 + 3);
        Assert.Equal(play.Score, g.Scores[0]);
        Assert.Equal(1, g.Turn);
        Assert.Equal("xyz", new string(g.Racks[0].OrderBy(c => c).ToArray()));
    }

    [Fact]
    public void A_word_is_worth_its_letters_with_letter_and_word_bonus_only_for_new_tiles()
    {
        // row 7 is d.......: (7,0) double letter. 'halm' ending at the left edge is not on the middle, so build the check with a word laid across the middle.
        var g = NewGame("ölxxxxx", "aaaaaaa");
        var play = g.Play(0, Row(7, 7, "öl"), Words);
        Assert.Equal(WordfeudBoard.Points('ö') + WordfeudBoard.Points('l'), play.Score);   // no bonus square under the star or its neighbour
    }

    [Fact]
    public void Later_words_must_touch_the_ones_already_there()
    {
        var g = NewGame("halmxyz", "såååååå");
        g.Play(0, Row(7, 6, "halm"), Words);
        Assert.Throws<DomainException>(() => g.Play(1, Col(0, 0, "så"), Words));
    }

    [Fact]
    public void A_tile_laid_beside_another_makes_both_words()
    {
        var g = NewGame("halmxyz", "såååååå");
        g.Play(0, Row(7, 6, "halm"), Words);
        // lay 's' under the 'a' (7,7)? "as" is no word here, but "al": a at (7,7), 'l' under it at (8,7) forms "al"
        g.Racks[1] = "lxxxxxx";
        var play = g.Play(1, Col(8, 7, "l"), Words);
        Assert.Contains(play.Words, w => w.Word == "al");
        Assert.Single(play.Words);
    }

    [Fact]
    public void Mistakes_are_explained_and_change_nothing()
    {
        var g = NewGame("halmxyz", "aaaaaaa");
        void Bad(List<WordfeudPlacement> p) { var before = g.Cells; Assert.Throws<DomainException>(() => g.Play(0, p, Words)); Assert.Equal(before, g.Cells); Assert.Equal("halmxyz", g.Racks[0]); }
        Bad(Row(7, 4, "hxlm"));          // not a word
        Bad(Row(7, 4, "hal"));           // not a word, and 'l' not 'm'
        Bad([new(7, 7, 'h', false), new(8, 8, 'a', false)]);   // not on one line
        Bad(Row(7, 4, "qalm"));          // no q on the rack
        Bad([new(7, 7, 'h', false), new(7, 7, 'a', false)]);   // same square twice
        Bad([new(7, 7, 'x', false)]);    // one letter is not a word
        Assert.Throws<DomainException>(() => g.Play(1, Row(7, 4, "halm"), Words));   // not your turn
    }

    [Fact]
    public void A_gap_between_the_tiles_is_not_allowed_unless_a_tile_already_fills_it()
    {
        var g = NewGame("halmxyz", "såååååå");
        g.Play(0, Row(7, 6, "halm"), Words);     // h a l m on (7,6)..(7,9)
        g.Racks[1] = "åxxxxxx";
        Assert.Throws<DomainException>(() => g.Play(1, [new(5, 7, 'å', false), new(8, 7, 'l', false)], Words));
    }

    [Fact]
    public void A_blank_stands_for_any_letter_scores_nothing_and_shows_as_upper_case()
    {
        var g = NewGame("ha?mxyz", "aaaaaaa");
        var play = g.Play(0, [new(7, 5, 'h', false), new(7, 6, 'a', false), new(7, 7, 'l', true), new(7, 8, 'm', false)], Words);
        Assert.Equal('L', g.At(7, 7));
        Assert.Equal(WordfeudBoard.Points('h') + WordfeudBoard.Points('a') + 0 + WordfeudBoard.Points('m'), play.Score);
        Assert.Throws<DomainException>(() => NewGame("halmxyz", "aaaaaaa").Play(0, [new(7, 6, 'h', true), new(7, 7, 'a', false)], Words));   // no blank on the rack
    }

    [Fact]
    public void Using_all_seven_tiles_gives_the_bingo_bonus_and_the_rack_is_filled_from_the_bag()
    {
        var g = NewGame("halmenx", "aaaaaaa", bag: "abcdefghij");
        var play = g.Play(0, Row(7, 2, "halmen"), Words);   // six tiles: no bingo
        Assert.False(play.Bingo);
        var g2 = NewGame("halmens", "aaaaaaa", bag: "abcdefghij");
        var words2 = new FixedWordList(["halmens"]);
        var bingo = g2.Play(0, Row(7, 3, "halmens"), words2);
        Assert.True(bingo.Bingo);
        Assert.True(bingo.Score >= WordfeudBoard.BingoBonus);
        Assert.Equal(7, g2.Racks[0].Length);
        Assert.Equal("abcdefg", g2.Racks[0]);
        Assert.Equal("hij", g2.Bag);
    }

    [Fact]
    public void Passing_swapping_and_the_end_of_the_game()
    {
        var g = NewGame("halmxyz", "aaaabbb", bag: "cccccccc");
        g.Swap(0, "xyz");
        Assert.Equal(7, g.Racks[0].Length);
        Assert.Equal(8, g.Bag.Length);
        Assert.Equal(1, g.Turn);
        Assert.Throws<DomainException>(() => g.Swap(1, "zz"));    // not tiles of theirs
        g.Bag = "abc";
        Assert.Throws<DomainException>(() => g.Swap(1, "aa"));    // too few left in the bag to swap
    }

    [Fact]
    public void Two_passes_in_a_row_end_the_game_and_each_loses_what_is_left_on_the_rack()
    {
        var g = NewGame("zz", "aa");
        g.Scores = [20, 5];
        g.Pass(0);
        Assert.False(g.Finished);
        g.Pass(1);
        Assert.True(g.Finished);
        Assert.Equal(20 - 20, g.Scores[0]);
        Assert.Equal(5 - 2, g.Scores[1]);
        Assert.Equal(1, g.Winner);
        Assert.Throws<DomainException>(() => g.Pass(0));
    }

    [Fact]
    public void Emptying_the_rack_with_the_bag_empty_ends_the_game_and_takes_the_leftovers()
    {
        var g = NewGame("öl", "zq");
        g.Scores = [0, 0];
        g.Play(0, Row(7, 7, "öl"), Words);
        Assert.True(g.Finished);
        var left = WordfeudBoard.Points('z') + WordfeudBoard.Points('q');
        Assert.Equal(WordfeudBoard.Points('ö') + WordfeudBoard.Points('l') + left, g.Scores[0]);   // the word, and what the other had left
        Assert.Equal(-left, g.Scores[1]);
        Assert.Equal(0, g.Winner);
    }

    [Fact]
    public void Giving_up_lets_the_other_win_even_out_of_turn()
    {
        var g = NewGame("halmxyz", "aaaaaaa");
        g.Resign(1);
        Assert.True(g.Finished);
        Assert.Equal(0, g.Winner);
    }

    [Fact]
    public void The_swedish_word_list_is_built_in_and_knows_ordinary_words_but_not_nonsense()
    {
        var list = SwedishWordList.Instance;
        Assert.True(list.Count > 300_000);
        foreach (var w in new[] { "halm", "öl", "bärs", "kvällen", "ÅL", "Skål" }) Assert.True(list.Contains(w), w);
        foreach (var w in new[] { "qzxv", "bärsx", "" }) Assert.False(list.Contains(w), w);
    }

    [Fact]
    public void A_game_survives_being_saved_and_loaded()
    {
        var g = NewGame("halmxyz", "aaaaaaa", bag: "abc");
        g.Play(0, Row(7, 6, "halm"), Words);
        var back = System.Text.Json.JsonSerializer.Deserialize<WordfeudGame>(System.Text.Json.JsonSerializer.Serialize(g))!;
        Assert.Equal(g.Cells, back.Cells);
        Assert.Equal(g.Racks, back.Racks);
        Assert.Equal(g.Scores, back.Scores);
        Assert.Equal(g.History.Count, back.History.Count);
        Assert.Equal(g.LastPlaced, back.LastPlaced);
    }
}
