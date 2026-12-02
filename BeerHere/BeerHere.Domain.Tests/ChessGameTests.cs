using BeerHere.Domain.Chess;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Xunit;

namespace BeerHere.Domain.Tests;

public class ChessGameTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 20, 0, 0, TimeSpan.Zero);
    private readonly UserId _anna = UserId.New();
    private readonly UserId _bosse = UserId.New();

    private ChessGame Started(TimeControl? tc = null)
    {
        var game = ChessGame.Challenge(_anna, _bosse, challengerIsWhite: true, tc ?? TimeControl.Live(5), T0);
        game.Accept(_bosse, T0);
        return game;
    }

    [Fact]
    public void A_challenge_gives_the_chosen_colour_and_waits_for_an_answer()
    {
        var game = ChessGame.Challenge(_anna, _bosse, challengerIsWhite: false, TimeControl.Live(10, 5), T0);

        Assert.Equal(ChessGameStatus.Invited, game.Status);
        Assert.Equal(_bosse, game.WhiteId);
        Assert.Equal(_anna, game.BlackId);
        Assert.Null(game.Turn);
        Assert.Equal("10+5 min", game.TimeControl.Label);
    }

    [Fact]
    public void Only_the_invited_friend_can_accept_and_an_old_invitation_has_expired()
    {
        var game = ChessGame.Challenge(_anna, _bosse, true, TimeControl.Live(5), T0);

        Assert.Throws<DomainException>(() => game.Accept(_anna, T0));                                     // not your own invitation
        Assert.Throws<DomainException>(() => game.Accept(_bosse, T0 + ChessGame.LiveInviteLifetime.Add(TimeSpan.FromSeconds(1))));
        Assert.True(game.ExpireInviteIfOld(T0.AddMinutes(6)));
        Assert.Equal(ChessGameStatus.Cancelled, game.Status);
    }

    [Fact]
    public void A_daily_invitation_stays_open_longer_than_a_live_one()
    {
        var live = ChessGame.Challenge(_anna, _bosse, true, TimeControl.Live(5), T0);
        var daily = ChessGame.Challenge(_anna, _bosse, true, TimeControl.Daily(24), T0);

        Assert.True(live.ExpireInviteIfOld(T0.AddHours(1)));
        Assert.False(daily.ExpireInviteIfOld(T0.AddHours(1)));
    }

    [Fact]
    public void Players_take_turns_and_cannot_play_out_of_turn()
    {
        var game = Started();

        Assert.Throws<DomainException>(() => game.Play(_bosse, "e7e5", T0));   // white starts
        game.Play(_anna, "e2e4", T0.AddSeconds(3));
        Assert.Equal(_bosse, game.Turn);
        Assert.Throws<DomainException>(() => game.Play(_anna, "d2d4", T0.AddSeconds(4)));
        Assert.Throws<DomainException>(() => game.Play(_bosse, "e7e3", T0.AddSeconds(4)));   // illegal move
        Assert.Equal(["e4"], game.WrittenMoves());
    }

    [Fact]
    public void Only_the_player_to_move_loses_time_and_a_bonus_is_added_after_each_move()
    {
        var game = Started(TimeControl.Live(5, 2));

        Assert.Equal(300_000, game.RemainingMs(white: true, T0));
        Assert.Equal(290_000, game.RemainingMs(white: true, T0.AddSeconds(10)));
        Assert.Equal(300_000, game.RemainingMs(white: false, T0.AddSeconds(10)));   // black's clock is not running

        game.Play(_anna, "e2e4", T0.AddSeconds(10));
        Assert.Equal(292_000, game.RemainingMs(white: true, T0.AddSeconds(10)));    // 300 - 10 + 2
    }

    [Fact]
    public void A_daily_game_gives_the_full_time_again_for_every_move()
    {
        var game = Started(TimeControl.Daily(24));

        game.Play(_anna, "e2e4", T0.AddHours(20));
        Assert.Equal(24 * 3600 * 1000L, game.RemainingMs(white: true, T0.AddHours(20)));
        Assert.Equal(4 * 3600 * 1000L, game.RemainingMs(white: false, T0.AddHours(40)));   // black got 24 hours at hour 20 and 20 of them are gone
    }

    [Fact]
    public void Running_out_of_time_loses_the_game()
    {
        var game = Started(TimeControl.Live(1));

        Assert.False(game.FlagIfExpired(T0.AddSeconds(59)));
        Assert.True(game.FlagIfExpired(T0.AddSeconds(61)));
        Assert.Equal(ChessResult.BlackWins, game.Result);
        Assert.Equal(ChessEnd.Timeout, game.End);
        Assert.Throws<DomainException>(() => game.Play(_anna, "e2e4", T0.AddSeconds(62)));
    }

    [Fact]
    public void A_move_made_after_the_time_is_gone_is_refused()
    {
        var game = Started(TimeControl.Live(1));
        Assert.Throws<DomainException>(() => game.Play(_anna, "e2e4", T0.AddSeconds(90)));
    }

    [Fact]
    public void Checkmate_ends_the_game_with_a_win()
    {
        var game = Started();
        var t = T0;
        foreach (var (who, uci) in new[] { (_anna, "f2f3"), (_bosse, "e7e5"), (_anna, "g2g4"), (_bosse, "d8h4") })
            game.Play(who, uci, t = t.AddSeconds(2));

        Assert.Equal(ChessGameStatus.Finished, game.Status);
        Assert.Equal(ChessResult.BlackWins, game.Result);
        Assert.Equal(ChessEnd.Checkmate, game.End);
        Assert.Equal(1.0, game.ScoreFor(_bosse));
        Assert.Equal(0.0, game.ScoreFor(_anna));
    }

    [Fact]
    public void Resigning_gives_the_win_to_the_other_player()
    {
        var game = Started();
        game.Resign(_anna, T0.AddSeconds(5));

        Assert.Equal(ChessResult.BlackWins, game.Result);
        Assert.Equal(ChessEnd.Resignation, game.End);
    }

    [Fact]
    public void A_draw_needs_the_other_player_to_agree()
    {
        var game = Started();
        game.OfferDraw(_anna, T0);

        Assert.Throws<DomainException>(() => game.AnswerDraw(_anna, true, T0));   // you cannot accept your own offer
        game.AnswerDraw(_bosse, accept: false, T0);
        Assert.Null(game.DrawOfferedBy);

        game.OfferDraw(_bosse, T0);
        game.AnswerDraw(_anna, accept: true, T0);
        Assert.Equal(ChessResult.Draw, game.Result);
        Assert.Equal(0.5, game.ScoreFor(_anna));
    }

    [Fact]
    public void A_move_cancels_a_draw_offer()
    {
        var game = Started();
        game.OfferDraw(_anna, T0);
        game.Play(_anna, "e2e4", T0.AddSeconds(1));
        Assert.Null(game.DrawOfferedBy);
    }

    [Fact]
    public void The_same_position_three_times_is_a_draw()
    {
        var game = Started();
        var t = T0;
        // both sides move a knight out and back, twice
        foreach (var uci in new[] { "g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8" })
            game.Play(game.Turn!.Value, uci, t = t.AddSeconds(1));

        Assert.Equal(ChessEnd.Repetition, game.End);
        Assert.Equal(ChessResult.Draw, game.Result);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(180, 60, true)]
    [InlineData(181, 0, false)]
    [InlineData(5, 61, false)]
    public void The_live_time_must_be_within_the_limits(int minutes, int bonus, bool ok)
    {
        if (ok) Assert.Equal(minutes * 60, TimeControl.Live(minutes, bonus).InitialSeconds);
        else Assert.Throws<DomainException>(() => TimeControl.Live(minutes, bonus));
    }

    [Fact]
    public void The_daily_time_must_be_between_an_hour_and_a_week()
    {
        Assert.Equal("1 dygn per drag", TimeControl.Daily(24).Label);
        Assert.Equal("6 tim per drag", TimeControl.Daily(6).Label);
        Assert.Throws<DomainException>(() => TimeControl.Daily(0));
        Assert.Throws<DomainException>(() => TimeControl.Daily(24 * 8));
    }
}

public class ChessRatingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 20, 0, 0, TimeSpan.Zero);
    private readonly UserId _anna = UserId.New();
    private readonly UserId _bosse = UserId.New();

    /// <summary>A finished game of four moves where the first player wins by resigning at the end (or a draw by agreement).</summary>
    private ChessGame Game(UserId white, UserId black, ChessResult result, int day)
    {
        var game = ChessGame.Challenge(white, black, true, TimeControl.Live(5), T0.AddDays(day));
        game.Accept(black, T0.AddDays(day));
        var t = T0.AddDays(day);
        foreach (var (who, uci) in new[] { (white, "e2e4"), (black, "e7e5"), (white, "g1f3"), (black, "b8c6") })
            game.Play(who, uci, t = t.AddSeconds(5));
        if (result == ChessResult.Draw) { game.OfferDraw(white, t); game.AnswerDraw(black, true, t); }
        else game.Resign(result == ChessResult.WhiteWins ? black : white, t);
        return game;
    }

    [Fact]
    public void Equal_players_split_the_points_and_the_total_stays_the_same()
    {
        var table = ChessRating.Calculate([Game(_anna, _bosse, ChessResult.WhiteWins, 1)]);

        Assert.Equal(1216, table[_anna].Rating);                  // 1200 + 32 * (1 - 0.5)
        Assert.Equal(1184, table[_bosse].Rating);
        Assert.Equal((1, 1, 0, 0), (table[_anna].Games, table[_anna].Wins, table[_anna].Draws, table[_anna].Losses));
        Assert.True(table[_anna].Provisional);
    }

    [Fact]
    public void A_draw_between_equals_changes_nothing_and_beating_a_stronger_player_pays_more()
    {
        Assert.Equal(1200, ChessRating.Calculate([Game(_anna, _bosse, ChessResult.Draw, 1)])[_anna].Rating);

        var table = ChessRating.Calculate([
            Game(_anna, _bosse, ChessResult.WhiteWins, 1),    // Anna 1216, Bosse 1184
            Game(_bosse, _anna, ChessResult.WhiteWins, 2)]);  // Bosse wins as the underdog
        Assert.True(table[_bosse].Rating > 1200);             // regained more than he lost
        Assert.Equal(table[_anna].Games, 2);
    }

    [Fact]
    public void Games_that_ended_almost_at_once_do_not_count()
    {
        var quick = ChessGame.Challenge(_anna, _bosse, true, TimeControl.Live(5), T0);
        quick.Accept(_bosse, T0);
        quick.Resign(_bosse, T0.AddSeconds(2));

        Assert.Empty(ChessRating.Calculate([quick]));
    }
}
