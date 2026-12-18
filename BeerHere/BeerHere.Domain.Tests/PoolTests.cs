using BeerHere.Domain.Pool;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Xunit;

namespace BeerHere.Domain.Tests;

public class PoolPhysicsTests
{
    private static PoolBalls Table(params (int Ball, double X, double Y)[] balls)
    {
        var table = new PoolBalls();
        for (var i = 0; i < PoolBalls.Count; i++) table.Potted[i] = true;
        foreach (var (ball, x, y) in balls)
        {
            table.Potted[ball] = false;
            table.X[ball] = x;
            table.Y[ball] = y;
        }
        return table;
    }

    private static double Gap(PoolBalls b, int i, int j) => Math.Sqrt(Math.Pow(b.X[i] - b.X[j], 2) + Math.Pow(b.Y[i] - b.Y[j], 2));

    [Theory]
    [InlineData(PoolVariant.EightBall, 16)]
    [InlineData(PoolVariant.NineBall, 10)]
    public void The_rack_has_every_ball_on_the_cloth_and_none_touching(PoolVariant variant, int onTable)
    {
        var rack = PoolBalls.Rack(variant);

        Assert.Equal(onTable, Enumerable.Range(0, 16).Count(i => !rack.Potted[i]));
        for (var i = 0; i < 16; i++)
        {
            if (rack.Potted[i]) continue;
            Assert.InRange(rack.X[i], PoolTable.Radius, PoolTable.Width - PoolTable.Radius);
            Assert.InRange(rack.Y[i], PoolTable.Radius, PoolTable.Height - PoolTable.Radius);
            for (var j = i + 1; j < 16; j++)
                if (!rack.Potted[j]) Assert.True(Gap(rack, i, j) >= 2 * PoolTable.Radius, $"balls {i} and {j} overlap");
        }
    }

    [Fact]
    public void The_eight_is_in_the_middle_of_the_rack_with_a_solid_and_a_stripe_in_the_back_corners()
    {
        var rack = PoolBalls.Rack(PoolVariant.EightBall);
        var back = Enumerable.Range(1, 15).Where(i => rack.X[i] > PoolTable.Width * 0.75 + 3.5 * Math.Sqrt(3) * PoolTable.Radius).ToList();   // the last row

        Assert.Equal(5, back.Count);
        var corners = new[] { back.MinBy(i => rack.Y[i]), back.MaxBy(i => rack.Y[i]) };
        Assert.Contains(corners, i => PoolRules.GroupOf(i) == PoolGroup.Solids);
        Assert.Contains(corners, i => PoolRules.GroupOf(i) == PoolGroup.Stripes);
        Assert.InRange(rack.Y[8], PoolTable.Height / 2 - 0.5, PoolTable.Height / 2 + 0.5);
    }

    [Fact]
    public void The_nine_is_in_the_middle_of_the_diamond()
    {
        var rack = PoolBalls.Rack(PoolVariant.NineBall);
        Assert.InRange(rack.Y[9], PoolTable.Height / 2 - 0.5, PoolTable.Height / 2 + 0.5);
        Assert.True(rack.X[1] < rack.X[9] && rack.X[9] < rack.X[8]);   // the one at the front, the eight at the back
    }

    [Fact]
    public void A_break_hits_the_rack_comes_to_rest_and_leaves_every_ball_on_the_table_or_in_a_pocket()
    {
        var shot = PoolSimulator.Simulate(PoolBalls.Rack(), angle: 0, power: 1);

        Assert.Equal(1, shot.FirstContact);   // the apex ball is straight ahead
        Assert.True(shot.ReachedCushionAfterContact);
        Assert.NotEmpty(shot.Events);
        Assert.InRange(shot.Frames.Count, 10, 30 * ShotSimulation.FramesPerSecond + 2);

        for (var i = 0; i < 16; i++)
        {
            if (shot.Final.Potted[i]) continue;
            Assert.InRange(shot.Final.X[i], PoolTable.Radius - 0.01, PoolTable.Width - PoolTable.Radius + 0.01);
            Assert.InRange(shot.Final.Y[i], PoolTable.Radius - 0.01, PoolTable.Height - PoolTable.Radius + 0.01);
            for (var j = i + 1; j < 16; j++)
                if (!shot.Final.Potted[j]) Assert.True(Gap(shot.Final, i, j) >= 2 * PoolTable.Radius - 0.1, $"balls {i} and {j} overlap at rest");
        }
        // the last two frames are the same: everything has stopped
        Assert.All(shot.Frames[^1].Zip(shot.Frames[^2]).Where(p => p.First >= 0), p => Assert.InRange(Math.Abs(p.First - p.Second), 0, 1));   // balls still on the table sit still
    }

    [Fact]
    public void The_same_shot_always_gives_the_same_result()
    {
        var a = PoolSimulator.Simulate(PoolBalls.Rack(), 0.03, 0.9);
        var b = PoolSimulator.Simulate(PoolBalls.Rack(), 0.03, 0.9);

        Assert.Equal(a.Final.Serialize(), b.Final.Serialize());
        Assert.Equal(a.Frames.Count, b.Frames.Count);
        Assert.Equal(a.Potted, b.Potted);
    }

    [Fact]
    public void Balls_are_saved_and_loaded_without_changing()
    {
        var shot = PoolSimulator.Simulate(PoolBalls.Rack(), 0.1, 0.7);
        var text = shot.Final.Serialize();
        Assert.Equal(text, PoolBalls.Parse(text).Serialize());
    }

    [Fact]
    public void A_ball_hit_straight_towards_a_pocket_falls_in()
    {
        var table = Table((0, 100, 70), (1, 100, 40));
        var shot = PoolSimulator.Simulate(table, -Math.PI / 2, 0.8);   // up the table into the side pocket

        Assert.Equal(1, shot.FirstContact);
        Assert.Contains(1, shot.Potted);
        Assert.DoesNotContain(0, shot.Potted);
        Assert.Contains(shot.Events, e => e.Type == 2 && e.A == 1);
        Assert.True(shot.Final.Potted[1]);
    }

    [Fact]
    public void A_cue_ball_sent_into_a_corner_is_a_scratch()
    {
        var shot = PoolSimulator.Simulate(Table((0, 30, 30), (1, 150, 80)), -3 * Math.PI / 4, 0.6);
        Assert.Contains(0, shot.Potted);
        Assert.Null(shot.FirstContact);
    }

    [Fact]
    public void A_soft_shot_stops_before_it_arrives()
    {
        var shot = PoolSimulator.Simulate(Table((0, 50, 50), (1, 180, 50)), 0, 0.05);   // 19 cm per second: it dies after a few centimetres
        Assert.Null(shot.FirstContact);
        Assert.True(shot.Final.X[0] < 70);
        Assert.False(shot.ReachedCushionAfterContact);
    }

    [Fact]
    public void A_ball_that_hits_the_cushion_bounces_back_slower()
    {
        var shot = PoolSimulator.Simulate(Table((0, 50, 50)), Math.PI, 0.5);   // towards the left edge, away from the pockets
        Assert.Contains(shot.Events, e => e.Type == 1);
        Assert.True(shot.Final.X[0] > PoolTable.Radius + 1);                   // it came back off the cushion
    }

    [Fact]
    public void A_head_on_hit_hands_the_speed_over()
    {
        var shot = PoolSimulator.Simulate(Table((0, 60, 50), (1, 80, 50)), 0, 0.3);   // a gentle hit, straight on
        Assert.Equal(1, shot.FirstContact);
        Assert.True(shot.Final.X[1] > 85);                  // the object ball rolled on
        Assert.True(shot.Final.X[0] < shot.Final.X[1]);     // and the cue ball stayed behind it
    }
}

public class PoolRulesTests
{
    private static ShotSimulation Shot(int? first, bool cushion, params int[] potted) => new()
    {
        Final = new PoolBalls(), Frames = [], Events = [], FirstContact = first, Potted = [.. potted], ReachedCushionAfterContact = cushion,
    };

    private static PoolBalls Full() => PoolBalls.Rack();

    private static PoolBalls WithPotted(params int[] ids)
    {
        var balls = PoolBalls.Rack();
        foreach (var id in ids) balls.Potted[id] = true;
        return balls;
    }

    // ---- Eight-ball ----

    [Fact]
    public void On_an_open_table_the_first_ball_that_falls_decides_the_group_and_the_turn_goes_on()
    {
        var j = PoolRules.JudgeEightBall(Full(), PoolGroup.None, tableBroken: true, Shot(first: 2, cushion: true, potted: 11));

        Assert.False(j.Foul);
        Assert.Equal(PoolGroup.Stripes, j.AssignedGroup);
        Assert.True(j.KeepsTurn);
    }

    [Fact]
    public void Missing_everything_ends_the_turn_without_a_foul()
    {
        var j = PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(first: 3, cushion: true));
        Assert.False(j.Foul);
        Assert.False(j.KeepsTurn);
    }

    [Theory]
    [InlineData(null, true, "träffade ingen")]
    [InlineData(8, true, "Åttan")]
    [InlineData(2, false, "kanten")]
    public void Fouls_on_an_open_table(int? first, bool cushion, string text)
    {
        var j = PoolRules.JudgeEightBall(Full(), PoolGroup.None, true, Shot(first, cushion));
        Assert.True(j.Foul);
        Assert.Contains(text, j.FoulText);
        Assert.False(j.KeepsTurn);
    }

    [Fact]
    public void Hitting_the_other_players_ball_first_is_a_foul_and_so_is_a_scratch()
    {
        Assert.True(PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(10, true)).Foul);
        var scratch = PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(2, true, 0, 3));
        Assert.True(scratch.Foul);
        Assert.False(scratch.KeepsTurn);   // even though a ball fell
    }

    [Fact]
    public void Potting_an_own_ball_keeps_the_turn_but_only_the_opponents_ball_does_not()
    {
        Assert.True(PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(2, true, 3)).KeepsTurn);
        Assert.False(PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(2, true, 12)).KeepsTurn);
    }

    [Fact]
    public void After_clearing_the_group_the_eight_must_be_hit_first()
    {
        var cleared = WithPotted(1, 2, 3, 4, 5, 6, 7);
        Assert.True(PoolRules.JudgeEightBall(cleared, PoolGroup.Solids, true, Shot(9, true)).Foul);
        Assert.False(PoolRules.JudgeEightBall(cleared, PoolGroup.Solids, true, Shot(8, true)).Foul);
    }

    [Fact]
    public void Potting_the_eight_wins_only_when_the_group_is_cleared_and_there_is_no_foul()
    {
        var cleared = WithPotted(1, 2, 3, 4, 5, 6, 7);
        Assert.Equal(ShotVerdict.ShooterWins, PoolRules.JudgeEightBall(cleared, PoolGroup.Solids, true, Shot(8, true, 8)).Verdict);
        Assert.Equal(ShotVerdict.ShooterLoses, PoolRules.JudgeEightBall(cleared, PoolGroup.Solids, true, Shot(8, true, 8, 0)).Verdict);   // scratching
        Assert.Equal(ShotVerdict.ShooterLoses, PoolRules.JudgeEightBall(Full(), PoolGroup.Solids, true, Shot(3, true, 8)).Verdict);        // too early
        Assert.Equal(ShotVerdict.ShooterLoses, PoolRules.JudgeEightBall(Full(), PoolGroup.None, true, Shot(3, true, 8)).Verdict);          // table still open
    }

    [Fact]
    public void The_eight_on_the_opening_shot_means_a_new_rack_for_the_same_player()
    {
        var j = PoolRules.JudgeEightBall(Full(), PoolGroup.None, tableBroken: false, Shot(1, true, 8));
        Assert.True(j.Rerack);
        Assert.Equal(ShotVerdict.Continue, j.Verdict);
    }

    [Fact]
    public void Balls_that_fall_on_the_opening_shot_keep_the_turn_but_do_not_choose_groups()
    {
        var j = PoolRules.JudgeEightBall(Full(), PoolGroup.None, tableBroken: false, Shot(1, true, 5));
        Assert.True(j.KeepsTurn);
        Assert.Equal(PoolGroup.None, j.AssignedGroup);
    }

    // ---- Nine-ball ----

    [Fact]
    public void In_nine_ball_the_lowest_ball_must_be_hit_first()
    {
        Assert.False(PoolRules.JudgeNineBall(Full(), Shot(1, true)).Foul);
        var wrong = PoolRules.JudgeNineBall(Full(), Shot(3, true));
        Assert.True(wrong.Foul);
        Assert.Contains("1", wrong.FoulText);

        var oneGone = WithPotted(1);
        Assert.False(PoolRules.JudgeNineBall(oneGone, Shot(2, true)).Foul);
        Assert.True(PoolRules.JudgeNineBall(oneGone, Shot(3, true)).Foul);
    }

    [Fact]
    public void Any_ball_that_falls_in_nine_ball_keeps_the_turn()
    {
        Assert.True(PoolRules.JudgeNineBall(Full(), Shot(1, true, 6)).KeepsTurn);
        Assert.False(PoolRules.JudgeNineBall(Full(), Shot(1, true)).KeepsTurn);
    }

    [Fact]
    public void The_nine_wins_even_as_a_combination_but_is_put_back_after_a_foul()
    {
        Assert.Equal(ShotVerdict.ShooterWins, PoolRules.JudgeNineBall(Full(), Shot(1, true, 9)).Verdict);

        var foul = PoolRules.JudgeNineBall(Full(), Shot(1, true, 9, 0));   // potted the nine and scratched
        Assert.True(foul.Foul);
        Assert.Equal(ShotVerdict.Continue, foul.Verdict);
        Assert.True(foul.RespotNine);
    }
}

public class PoolGameTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);
    private readonly UserId _anna = UserId.New();
    private readonly UserId _bosse = UserId.New();

    private PoolGame Started(PoolVariant variant = PoolVariant.EightBall, int stake = 0, ShotClock? clock = null)
    {
        var game = PoolGame.Challenge(_anna, _bosse, challengerBreaks: true, clock ?? ShotClock.Live(60), variant, stake, T0);
        game.Accept(_bosse, T0);
        return game;
    }

    [Fact]
    public void A_challenge_waits_for_the_friend_and_the_breaker_starts()
    {
        var game = PoolGame.Challenge(_anna, _bosse, challengerBreaks: false, ShotClock.Live(45), PoolVariant.NineBall, 10, T0);

        Assert.Equal(PoolStatus.Invited, game.Status);
        Assert.Equal(_bosse, game.PlayerOneId);                  // the friend breaks
        Assert.Equal(10, game.Stake);
        Assert.Null(game.TurnId);
        Assert.Throws<DomainException>(() => game.Accept(_anna, T0));   // not your own challenge

        game.Accept(_bosse, T0);
        Assert.Equal(PoolStatus.Active, game.Status);
        Assert.Equal(_bosse, game.TurnId);
        Assert.Equal(BallInHand.Behind, game.BallInHand);
    }

    [Fact]
    public void The_stake_and_the_time_must_be_within_the_limits()
    {
        Assert.Throws<DomainException>(() => PoolGame.Challenge(_anna, _bosse, true, ShotClock.Live(60), PoolVariant.EightBall, -1, T0));
        Assert.Throws<DomainException>(() => PoolGame.Challenge(_anna, _bosse, true, ShotClock.Live(60), PoolVariant.EightBall, PoolGame.MaxStake + 1, T0));
        Assert.Throws<DomainException>(() => ShotClock.Live(5));
        Assert.Throws<DomainException>(() => ShotClock.Live(600));       // between a live game and a daily one
        Assert.Throws<DomainException>(() => ShotClock.Daily(24 * 8));
        Assert.True(ShotClock.Live(45).IsLive);
        Assert.False(ShotClock.Daily(24).IsLive);
        Assert.Equal("1 dygn per skott", ShotClock.Daily(24).Label);
    }

    [Fact]
    public void Only_the_player_whose_turn_it_is_can_shoot_and_the_power_must_be_real()
    {
        var game = Started();

        Assert.Throws<DomainException>(() => game.Shoot(_bosse, 0, 0.5, null, null, T0));   // Anna breaks
        Assert.Throws<DomainException>(() => game.Shoot(_anna, 0, 0, null, null, T0));
        Assert.Throws<DomainException>(() => game.Shoot(_anna, double.NaN, 0.5, null, null, T0));
        game.Shoot(_anna, 0, 0.9, null, null, T0.AddSeconds(5));
        Assert.Equal(1, game.ShotCount);
        Assert.False(string.IsNullOrEmpty(game.LastShot));
    }

    [Fact]
    public void The_cue_ball_can_only_be_placed_where_the_rules_allow()
    {
        var game = Started();

        Assert.Throws<DomainException>(() => game.Shoot(_anna, 0, 0.5, 120, 50, T0));    // past the line on the opening shot
        Assert.Throws<DomainException>(() => game.Shoot(_anna, 0, 0.5, -5, 50, T0));     // off the table
        game.Shoot(_anna, 0, 0.5, 30, 40, T0.AddSeconds(2));                              // behind the line is fine
    }

    [Fact]
    public void The_same_break_gives_the_same_game_every_time()
    {
        var a = Started();
        var b = Started();
        a.Shoot(_anna, 0.02, 1, null, null, T0.AddSeconds(3));
        b.Shoot(_anna, 0.02, 1, null, null, T0.AddSeconds(3));

        Assert.Equal(a.Balls, b.Balls);
        Assert.Equal(a.TurnId == _anna, b.TurnId == _anna);
        Assert.Equal(a.PlayerOneGroup, b.PlayerOneGroup);
    }

    [Fact]
    public void A_foul_gives_the_other_player_the_cue_ball_in_hand()
    {
        var game = Started();
        // aim straight at a wall: the cue ball touches nothing
        game.Shoot(_anna, Math.PI / 2, 0.4, null, null, T0.AddSeconds(3));

        Assert.NotNull(game.LastShotFoul);
        Assert.Equal(_bosse, game.TurnId);
        Assert.Equal(BallInHand.Anywhere, game.BallInHand);
    }

    [Fact]
    public void Running_out_of_time_passes_the_turn_and_three_misses_lose_the_game()
    {
        var game = Started(clock: ShotClock.Live(30));

        Assert.False(game.PassTurnIfLate(T0.AddSeconds(20)));
        Assert.True(game.PassTurnIfLate(T0.AddSeconds(31)));
        Assert.Equal(_bosse, game.TurnId);
        Assert.Equal(BallInHand.Anywhere, game.BallInHand);
        Assert.Equal("Tiden tog slut", game.LastShotFoul);

        Assert.True(game.PassTurnIfLate(T0.AddSeconds(62)));    // Bosse misses
        Assert.True(game.PassTurnIfLate(T0.AddSeconds(93)));    // Anna misses again
        Assert.Equal(PoolStatus.Finished, game.Status);
        Assert.Equal(_bosse, game.WinnerId);                    // three misses in a row lost it (the count carries over)
        Assert.Equal(PoolEnd.Forfeit, game.End);
        Assert.Throws<DomainException>(() => game.Shoot(_anna, 0, 0.5, null, null, T0.AddSeconds(100)));
    }

    [Fact]
    public void A_late_shot_is_refused()
    {
        var game = Started(clock: ShotClock.Live(30));
        Assert.Throws<DomainException>(() => game.Shoot(_anna, 0, 0.5, null, null, T0.AddSeconds(31)));
    }

    [Fact]
    public void Resigning_gives_the_win_to_the_other_player()
    {
        var game = Started(stake: 20);
        game.Resign(_bosse, T0.AddSeconds(5));

        Assert.Equal(_anna, game.WinnerId);
        Assert.Equal(PoolEnd.Resignation, game.End);
        Assert.False(game.Settled);
        game.MarkSettled();
        Assert.True(game.Settled);
    }

    [Fact]
    public void An_old_invitation_expires()
    {
        var game = PoolGame.Challenge(_anna, _bosse, true, ShotClock.Live(60), PoolVariant.EightBall, 0, T0);
        Assert.Throws<DomainException>(() => game.Accept(_bosse, T0.AddMinutes(6)));
        Assert.True(game.ExpireInviteIfOld(T0.AddMinutes(6)));
        Assert.Equal(PoolStatus.Cancelled, game.Status);

        var daily = PoolGame.Challenge(_anna, _bosse, true, ShotClock.Daily(24), PoolVariant.EightBall, 0, T0);
        Assert.False(daily.ExpireInviteIfOld(T0.AddHours(30)));
    }

    [Fact]
    public void Remaining_balls_follow_the_variant()
    {
        Assert.Equal(Enumerable.Range(1, 9), Started(PoolVariant.NineBall).RemainingFor(_anna));
        Assert.Empty(Started().RemainingFor(_anna));   // eight-ball: no group yet
    }
}

public class PoolSpinTests
{
    private static PoolBalls Table(params (int Ball, double X, double Y)[] balls)
    {
        var table = new PoolBalls();
        for (var i = 0; i < PoolBalls.Count; i++) table.Potted[i] = true;
        foreach (var (ball, x, y) in balls)
        {
            table.Potted[ball] = false;
            table.X[ball] = x;
            table.Y[ball] = y;
        }
        return table;
    }

    [Fact]
    public void Topspin_makes_the_cue_ball_follow_on_and_backspin_pulls_it_back()
    {
        var table = Table((0, 65, 50), (1, 90, 50));   // power low enough that the object ball does not come back off the far cushion
        var plain = PoolSimulator.Simulate(table, 0, 0.3);
        var follow = PoolSimulator.Simulate(table, 0, 0.3, 0, 1);
        var draw = PoolSimulator.Simulate(table, 0, 0.3, 0, -1);

        Assert.True(follow.Final.X[0] > plain.Final.X[0] + 3, $"follow {follow.Final.X[0]} vs plain {plain.Final.X[0]}");
        Assert.True(draw.Final.X[0] < plain.Final.X[0] - 15, $"draw {draw.Final.X[0]} vs plain {plain.Final.X[0]}");
        Assert.Equal(1, follow.FirstContact);
    }

    [Fact]
    public void Backspin_makes_the_cue_ball_slide_and_stop_short_while_topspin_runs_further()
    {
        // a gentle shot on an open table: the cloth grips the spinning ball, so backspin eats the speed and topspin adds to it
        var alone = Table((0, 40, 50));
        var plain = PoolSimulator.Simulate(alone, 0, 0.2);
        var draw = PoolSimulator.Simulate(alone, 0, 0.2, 0, -1);
        var follow = PoolSimulator.Simulate(alone, 0, 0.2, 0, 1);
        Assert.True(draw.Final.X[0] < plain.Final.X[0] - 15, $"draw {draw.Final.X[0]} plain {plain.Final.X[0]}");
        Assert.True(follow.Final.X[0] > plain.Final.X[0] + 3, $"follow {follow.Final.X[0]} plain {plain.Final.X[0]}");
    }

    [Fact]
    public void A_shot_is_never_longer_than_the_time_limit_and_a_break_is_over_in_a_few_seconds()
    {
        var shot = PoolSimulator.Simulate(PoolBalls.Rack(), 0, 1);
        Assert.InRange(shot.Frames.Count / (double)ShotSimulation.FramesPerSecond, 1, 12);
    }

    [Fact]
    public void A_cut_ball_is_thrown_a_little_off_the_line_and_the_cue_ball_slides_away()
    {
        // a half-ball cut: the object ball goes a little less cut than the geometry says, and everything stays on the table
        var table = Table((0, 60, 50), (1, 100, 50 - 4.5));
        var shot = PoolSimulator.Simulate(table, 0, 0.14);
        Assert.Equal(1, shot.FirstContact);
        Assert.True(shot.Final.Y[1] < 50 - 4.5 || shot.Potted.Contains(1));   // the object ball moves away from the cue ball's line
    }

    [Fact]
    public void Sidespin_changes_where_the_cue_ball_goes_after_a_cushion_and_the_two_sides_differ()
    {
        var table = Table((0, 50, 50));
        var plain = PoolSimulator.Simulate(table, 0.35, 0.6);
        var right = PoolSimulator.Simulate(table, 0.35, 0.6, 1, 0);
        var left = PoolSimulator.Simulate(table, 0.35, 0.6, -1, 0);

        Assert.NotEqual(plain.Final.Serialize(), right.Final.Serialize());
        Assert.NotEqual(right.Final.Serialize(), left.Final.Serialize());
        Assert.True(Math.Abs(right.Final.Y[0] - left.Final.Y[0]) > 1, $"{right.Final.Y[0]} vs {left.Final.Y[0]}");
    }

    [Fact]
    public void Spin_is_limited_to_the_edge_of_the_ball_and_bad_numbers_mean_no_spin()
    {
        var table = Table((0, 40, 50), (1, 90, 50));
        Assert.Equal(PoolSimulator.Simulate(table, 0, 0.5, 0, 1).Final.Serialize(), PoolSimulator.Simulate(table, 0, 0.5, 0, 5).Final.Serialize());
        Assert.Equal(PoolSimulator.Simulate(table, 0, 0.5).Final.Serialize(), PoolSimulator.Simulate(table, 0, 0.5, double.NaN, double.PositiveInfinity).Final.Serialize());
    }

    [Fact]
    public void A_shot_with_spin_is_still_the_same_every_time()
    {
        var a = PoolSimulator.Simulate(PoolBalls.Rack(), 0.02, 0.9, 0.4, -0.7);
        var b = PoolSimulator.Simulate(PoolBalls.Rack(), 0.02, 0.9, 0.4, -0.7);
        Assert.Equal(a.Final.Serialize(), b.Final.Serialize());
        Assert.Equal(a.Frames.Count, b.Frames.Count);
    }

    [Fact]
    public void A_game_shot_with_spin_is_accepted()
    {
        var anna = UserId.New();
        var bosse = UserId.New();
        var game = PoolGame.Challenge(anna, bosse, true, ShotClock.Live(60), PoolVariant.EightBall, 0, DateTimeOffset.UnixEpoch);
        game.Accept(bosse, DateTimeOffset.UnixEpoch);
        game.Shoot(anna, 0, 0.9, null, null, DateTimeOffset.UnixEpoch.AddSeconds(3), spinSide: 0.5, spinFollow: -0.5);
        Assert.Equal(1, game.ShotCount);
        Assert.Throws<DomainException>(() => PoolGame.Challenge(anna, bosse, true, ShotClock.Live(60), PoolVariant.EightBall, 0, DateTimeOffset.UnixEpoch)
            .Shoot(anna, 0, 0.9, null, null, DateTimeOffset.UnixEpoch, spinSide: double.NaN));
    }
}

public class PoolCalledPocketTests
{
    private static ShotSimulation EightInPocket(int pocket, params int[] alsoPotted) => new()
    {
        Final = new PoolBalls(), Frames = [],
        Events = [new ShotEvent(5, 2, 8, pocket, 60)],
        FirstContact = 8, Potted = [8, .. alsoPotted], ReachedCushionAfterContact = true,
    };

    private static PoolBalls SolidsGone()
    {
        var balls = PoolBalls.Rack();
        foreach (var id in PoolRules.BallsOf(PoolGroup.Solids)) balls.Potted[id] = true;
        return balls;
    }

    [Fact]
    public void The_eight_in_the_called_pocket_wins_and_in_another_pocket_loses()
    {
        var onEight = SolidsGone();

        Assert.Equal(ShotVerdict.ShooterWins, PoolRules.JudgeEightBall(onEight, PoolGroup.Solids, true, EightInPocket(2), calledPocket: 2).Verdict);

        var wrong = PoolRules.JudgeEightBall(onEight, PoolGroup.Solids, true, EightInPocket(4), calledPocket: 2);
        Assert.Equal(ShotVerdict.ShooterLoses, wrong.Verdict);
        Assert.Equal("Åttan lades i fel hål", wrong.FoulText);
        Assert.True(wrong.Foul);
    }

    [Fact]
    public void Without_a_called_pocket_the_old_rule_holds()
    {
        Assert.Equal(ShotVerdict.ShooterWins, PoolRules.JudgeEightBall(SolidsGone(), PoolGroup.Solids, true, EightInPocket(3)).Verdict);
    }

    [Fact]
    public void A_player_has_to_call_the_pocket_only_when_the_whole_group_is_gone_and_the_eight_is_still_there()
    {
        var table = SolidsGone();
        Assert.True(PoolRules.MustCallPocket(PoolVariant.EightBall, table, PoolGroup.Solids, tableBroken: true));
        Assert.False(PoolRules.MustCallPocket(PoolVariant.EightBall, table, PoolGroup.Stripes, true));         // stripes are still on the table
        Assert.False(PoolRules.MustCallPocket(PoolVariant.EightBall, table, PoolGroup.None, true));            // open table
        Assert.False(PoolRules.MustCallPocket(PoolVariant.EightBall, PoolBalls.Rack(), PoolGroup.Solids, true));
        Assert.False(PoolRules.MustCallPocket(PoolVariant.NineBall, table, PoolGroup.Solids, true));           // nine-ball has no calling
        Assert.False(PoolRules.MustCallPocket(PoolVariant.EightBall, table, PoolGroup.Solids, tableBroken: false));
    }

    [Fact]
    public void The_pocket_of_a_ball_is_read_from_the_shot()
    {
        var shot = EightInPocket(5);
        Assert.Equal(5, shot.PocketOf(8));
        Assert.Null(shot.PocketOf(3));
    }
}
