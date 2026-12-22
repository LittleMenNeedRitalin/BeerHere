using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Trivia;
using Xunit;

namespace BeerHere.Domain.Tests;

public sealed class TriviaTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    public static IEnumerable<object[]> AllCategories() => Enum.GetValues<TriviaCategory>().Select(c => new object[] { c });

    // ----- the question bank -----

    [Theory]
    [MemberData(nameof(AllCategories))]
    public void Every_category_has_enough_well_formed_questions(TriviaCategory category)
    {
        var all = TriviaBank.Of(category);
        Assert.True(all.Count >= 50, $"{category} has only {all.Count} questions");
        foreach (var q in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(q.Text), "empty question");
            Assert.True(q.Text.Length <= 160, "too long: " + q.Text);
            Assert.Equal(4, q.Options.Select(o => o.Trim().ToLowerInvariant()).Distinct().Count());
            Assert.All(q.Options, o => { Assert.False(string.IsNullOrWhiteSpace(o), "empty answer in: " + q.Text); Assert.True(o.Length <= 45, "long answer in: " + q.Text); });
        }
    }

    [Theory]
    [MemberData(nameof(AllCategories))]
    public void No_question_is_asked_twice_and_the_answer_is_not_in_the_question(TriviaCategory category)
    {
        var all = TriviaBank.Of(category);
        Assert.Equal(all.Count, all.Select(q => q.Text.Trim().ToLowerInvariant()).Distinct().Count());
        // a right answer that is a whole word in the question is a giveaway (short answers such as numbers are left out)
        foreach (var q in all.Where(q => q.Right.Length >= 5))
            Assert.DoesNotContain(" " + q.Right.ToLowerInvariant() + " ", " " + q.Text.ToLowerInvariant().Replace("?", " ").Replace(",", " ") + " ");
    }

    [Fact]
    public void The_right_answer_is_not_always_in_the_same_place_after_shuffling()
    {
        var places = new HashSet<int>();
        for (var seed = 0; seed < 40; seed++)
        {
            var g = Started(seed);
            g.Roll(0, new Random(seed)); g.Move(0, true, new Random(seed));
            if (g.Phase == TriviaPhase.Question) places.Add(g.CorrectIndex);
        }
        Assert.True(places.Count >= 3);
    }

    [Theory]
    [MemberData(nameof(AllCategories))]
    public void Every_category_has_enough_questions_of_each_difficulty(TriviaCategory category)
    {
        foreach (var level in Enum.GetValues<TriviaDifficulty>())
            Assert.True(TriviaBank.Of(category).Count(q => q.Level == level) >= 30, $"{category} has too few {level} questions");
    }

    /// <summary>Plays turns, answering as the seat on the move, until the game has asked this many questions.</summary>
    private static TriviaGame PlayQuestions(TriviaGame g, Random r, int count)
    {
        for (var i = 0; i < 2000 && g.Asked.Count < count && g.Phase != TriviaPhase.Finished; i++)
        {
            if (g.Phase == TriviaPhase.Roll) g.Roll(g.Turn, r);
            else if (g.Phase == TriviaPhase.Move) g.Move(g.Turn, true, r);
            else if (g.Phase == TriviaPhase.Question) g.Answer(g.Turn, (g.CorrectIndex + 1) % 4);   // wrong, so nobody collects pieces
            else break;
        }
        return g;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_chosen_difficulty_only_asks_questions_of_that_difficulty(int level)
    {
        var g = PlayQuestions(TriviaGame.Start([A, B], new Random(level), level), new Random(level + 10), 25);
        Assert.True(g.Asked.Count >= 25);
        foreach (var key in g.Asked)
        {
            var parts = key.Split(':');
            Assert.Equal(level, (int)TriviaBank.Of((TriviaCategory)int.Parse(parts[0]))[int.Parse(parts[1])].Level);
        }
    }

    [Fact]
    public void A_rematch_with_the_same_players_does_not_repeat_the_questions_of_the_first_game()
    {
        var first = PlayQuestions(TriviaGame.Start([A, B], new Random(3)), new Random(4), 40);
        var seen = first.Asked.ToList();
        var second = PlayQuestions(TriviaGame.Start([A, B], new Random(5), -1, seen), new Random(6), 20);
        Assert.True(second.Asked.Count >= 20);
        Assert.Empty(second.Asked.Intersect(seen));
    }

    [Fact]
    public void When_every_question_has_been_seen_the_ones_from_the_latest_games_come_last()
    {
        var everything = Enum.GetValues<TriviaCategory>().SelectMany(c => Enumerable.Range(0, TriviaBank.Of(c).Count).Select(i => (int)c + ":" + i)).ToList();
        var recent = everything.Where(k => int.Parse(k.Split(':')[1]) % 2 == 0).ToList();       // half of them were in the latest games
        var game = PlayQuestions(TriviaGame.Start([A, B], new Random(7), -1, everything, recent), new Random(8), 25);
        Assert.True(game.Asked.Count >= 25);
        Assert.Empty(game.Asked.Intersect(recent));
    }

    // ----- the game -----

    private static TriviaGame Started(int seed = 1, int players = 3) =>
        TriviaGame.Start(new[] { A, B, C }.Take(players).ToList(), new Random(seed));

    /// <summary>Plays the current seat's roll and move until it is a question (landing on roll-again squares rolls on).</summary>
    private static void ToQuestion(TriviaGame g, Random r)
    {
        for (var i = 0; i < 50 && g.Phase != TriviaPhase.Question; i++)
        {
            if (g.Phase == TriviaPhase.Roll) g.Roll(g.Turn, r);
            else if (g.Phase == TriviaPhase.Move) g.Move(g.Turn, true, r);
        }
    }

    [Fact]
    public void A_game_needs_two_to_six_players()
    {
        Assert.Throws<DomainException>(() => TriviaGame.Start([A], new Random(1)));
        Assert.Throws<DomainException>(() => TriviaGame.Start(Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToList(), new Random(1)));
    }

    [Fact]
    public void Everyone_starts_on_square_zero_without_wedges()
    {
        var g = Started();
        Assert.All(g.Positions, p => Assert.Equal(0, p));
        Assert.All(g.Wedges, w => Assert.Equal(0, w));
        Assert.Equal(TriviaPhase.Roll, g.Phase);
    }

    [Fact]
    public void The_board_has_one_wedge_square_of_each_colour()
    {
        var wedgeSquares = Enumerable.Range(0, TriviaGame.Squares).Where(TriviaGame.IsWedgeSquare).ToList();
        Assert.Equal(6, wedgeSquares.Count);
        Assert.Equal(6, wedgeSquares.Select(TriviaGame.CategoryOf).Distinct().Count());
        Assert.DoesNotContain(wedgeSquares, TriviaGame.IsRollAgain);
    }

    [Fact]
    public void Only_the_player_whose_turn_it_is_can_roll_and_only_in_the_right_phase()
    {
        var g = Started();
        var other = (g.Turn + 1) % 3;
        Assert.Throws<DomainException>(() => g.Roll(other, new Random(1)));
        g.Roll(g.Turn, new Random(1));
        Assert.Equal(TriviaPhase.Move, g.Phase);
        Assert.InRange(g.Dice, 1, 6);
        Assert.Throws<DomainException>(() => g.Roll(g.Turn, new Random(1)));
    }

    [Fact]
    public void The_two_targets_are_the_dice_forwards_and_backwards_round_the_ring()
    {
        var g = Started();
        g.Dice = 5;
        Assert.Equal((5, 37), g.Targets(0));
        g.Positions[0] = 40;
        Assert.Equal((3, 35), g.Targets(0));
    }

    [Fact]
    public void Moving_puts_the_pawn_on_the_chosen_square_and_asks_a_question_of_its_colour()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var g = Started(seed);
            var r = new Random(seed);
            var seat = g.Turn;
            g.Roll(seat, r);
            var (f, _) = g.Targets(seat);
            g.Move(seat, true, r);
            Assert.Equal(f, g.Positions[seat]);
            if (TriviaGame.IsRollAgain(f)) { Assert.Equal(TriviaPhase.Roll, g.Phase); continue; }
            Assert.Equal(TriviaPhase.Question, g.Phase);
            Assert.Equal((int)TriviaGame.CategoryOf(f), g.Category);
            Assert.Equal(4, g.Options.Count);
        }
    }

    [Fact]
    public void A_right_answer_lets_the_same_player_roll_again()
    {
        var g = Started(); var r = new Random(3);
        ToQuestion(g, r);
        var seat = g.Turn;
        g.Answer(seat, g.CorrectIndex);
        Assert.Equal(seat, g.Turn);
        Assert.Equal(TriviaPhase.Roll, g.Phase);
        Assert.True(g.Last!.WasRight);
    }

    [Fact]
    public void A_wrong_answer_passes_the_dice_and_shows_the_right_answer()
    {
        var g = Started(); var r = new Random(4);
        ToQuestion(g, r);
        var seat = g.Turn;
        var wrong = (g.CorrectIndex + 1) % 4;
        g.Answer(seat, wrong);
        Assert.Equal((seat + 1) % 3, g.Turn);
        Assert.Equal(TriviaPhase.Roll, g.Phase);
        Assert.False(g.Last!.WasRight);
        Assert.NotEqual(g.Last.Chosen, g.Last.Right);
    }

    [Fact]
    public void Only_the_player_on_the_move_can_answer()
    {
        var g = Started(); var r = new Random(5);
        ToQuestion(g, r);
        Assert.Throws<DomainException>(() => g.Answer((g.Turn + 1) % 3, 0));
        Assert.Throws<DomainException>(() => g.Answer(g.Turn, 9));
    }

    [Fact]
    public void A_right_answer_on_a_wedge_square_earns_that_colours_wedge_once()
    {
        var g = Started(); var r = new Random(6);
        var seat = g.Turn;
        g.Positions[seat] = 4; g.Dice = 3;           // forwards: square 7, a wedge square of colour 1
        g.Phase = TriviaPhase.Move;
        g.Move(seat, true, r);
        Assert.Equal(TriviaPhase.Question, g.Phase);
        g.Answer(seat, g.CorrectIndex);
        Assert.Equal(1 << 1, g.Wedges[seat]);
        Assert.True(g.Last!.GotWedge);

        g.Positions[seat] = 4; g.Dice = 3; g.Phase = TriviaPhase.Move;   // again: nothing new
        g.Move(seat, true, r);
        g.Answer(seat, g.CorrectIndex);
        Assert.Equal(1 << 1, g.Wedges[seat]);
        Assert.False(g.Last!.GotWedge);
    }

    [Fact]
    public void A_wrong_answer_on_a_wedge_square_earns_nothing()
    {
        var g = Started(); var r = new Random(7);
        var seat = g.Turn;
        g.Positions[seat] = 4; g.Dice = 3; g.Phase = TriviaPhase.Move;
        g.Move(seat, true, r);
        g.Answer(seat, (g.CorrectIndex + 1) % 4);
        Assert.Equal(0, g.Wedges[seat]);
    }

    [Fact]
    public void A_roll_again_square_gives_another_roll_without_a_question()
    {
        var g = Started(); var r = new Random(8);
        var seat = g.Turn;
        g.Positions[seat] = 1; g.Dice = 2; g.Phase = TriviaPhase.Move;     // square 3
        g.Move(seat, true, r);
        Assert.Equal(TriviaPhase.Roll, g.Phase);
        Assert.Equal(seat, g.Turn);
    }

    [Fact]
    public void With_all_six_wedges_the_next_player_picks_the_last_question_and_a_right_answer_wins()
    {
        var g = Started(); var r = new Random(9);
        var seat = g.Turn;
        g.Wedges[seat] = TriviaGame.AllWedges;
        g.Roll(seat, r);
        Assert.Equal(TriviaPhase.FinalPick, g.Phase);
        Assert.Equal((seat + 1) % 3, g.Chooser);
        Assert.Throws<DomainException>(() => g.PickCategory(seat, TriviaCategory.Sport, r));    // not yourself
        g.PickCategory(g.Chooser, TriviaCategory.Sport, r);
        Assert.Equal((int)TriviaCategory.Sport, g.Category);
        Assert.True(g.Final);
        g.Answer(seat, g.CorrectIndex);
        Assert.Equal(TriviaPhase.Finished, g.Phase);
        Assert.Equal(seat, g.WinnerSeat);
        Assert.Throws<DomainException>(() => g.Roll(seat, r));
    }

    [Fact]
    public void A_wrong_last_answer_keeps_the_wedges_and_passes_the_dice()
    {
        var g = Started(); var r = new Random(10);
        var seat = g.Turn;
        g.Wedges[seat] = TriviaGame.AllWedges;
        g.Roll(seat, r);
        g.PickCategory(g.Chooser, TriviaCategory.Historia, r);
        g.Answer(seat, (g.CorrectIndex + 1) % 4);
        Assert.Equal(TriviaPhase.Roll, g.Phase);
        Assert.Equal((seat + 1) % 3, g.Turn);
        Assert.Equal(TriviaGame.AllWedges, g.Wedges[seat]);
        Assert.Null(g.WinnerSeat);
    }

    [Fact]
    public void Questions_do_not_repeat_until_the_category_is_used_up()
    {
        var g = Started(); var r = new Random(11);
        var seen = new HashSet<string>();
        var n = TriviaBank.Of(TriviaCategory.Sport).Count;
        for (var i = 0; i < n; i++)
        {
            g.Phase = TriviaPhase.FinalPick; g.Turn = 0;
            g.PickCategory(g.Chooser, TriviaCategory.Sport, r);
            Assert.True(seen.Add(g.QuestionText), "repeated: " + g.QuestionText);
            g.Phase = TriviaPhase.Roll;
        }
        g.Phase = TriviaPhase.FinalPick; g.Turn = 0;
        g.PickCategory(g.Chooser, TriviaCategory.Sport, r);   // used up: starts over without failing
        Assert.Equal(TriviaPhase.Question, g.Phase);
    }

    [Fact]
    public void Every_move_is_written_in_the_log_so_the_page_can_tell_what_happened()
    {
        var g = Started(); var r = new Random(14);
        var seat = g.Turn;
        g.Roll(seat, r);
        Assert.Equal($"{seat}|slog {g.Dice}", g.Log[^1]);
        g.Move(seat, true, r);
        Assert.Contains(g.Log, l => l.StartsWith($"{seat}|gick medurs till "));
        if (g.Phase == TriviaPhase.Question)
        {
            g.Answer(seat, (g.CorrectIndex + 1) % 4);
            Assert.Contains("svarade fel", g.Log[^1]);
        }
        for (var i = 0; i < 40; i++) { g.Phase = TriviaPhase.Roll; g.Turn = 0; g.Roll(0, r); }
        Assert.True(g.Log.Count <= 12);
    }

    [Fact]
    public void The_game_survives_being_saved_as_json_between_moves()
    {
        var g = Started(); var r = new Random(12);
        ToQuestion(g, r);
        var copy = System.Text.Json.JsonSerializer.Deserialize<TriviaGame>(System.Text.Json.JsonSerializer.Serialize(g))!;
        Assert.Equal(g.QuestionText, copy.QuestionText);
        Assert.Equal(g.CorrectIndex, copy.CorrectIndex);
        copy.Answer(copy.Turn, copy.CorrectIndex);
        Assert.True(copy.Last!.WasRight);
    }

    [Fact]
    public void A_full_game_of_always_right_answers_ends_with_a_winner()
    {
        var g = Started(2, 2); var r = new Random(13);
        for (var i = 0; i < 5000 && g.Phase != TriviaPhase.Finished; i++)
        {
            switch (g.Phase)
            {
                case TriviaPhase.Roll: g.Roll(g.Turn, r); break;
                case TriviaPhase.Move: g.Move(g.Turn, r.Next(2) == 0, r); break;
                case TriviaPhase.Question: g.Answer(g.Turn, g.CorrectIndex); break;
                case TriviaPhase.FinalPick: g.PickCategory(g.Chooser, TriviaCategory.Geografi, r); break;
            }
        }
        Assert.Equal(TriviaPhase.Finished, g.Phase);
        Assert.NotNull(g.WinnerSeat);
        Assert.Equal(TriviaGame.AllWedges, g.Wedges[g.WinnerSeat!.Value]);
    }

}
