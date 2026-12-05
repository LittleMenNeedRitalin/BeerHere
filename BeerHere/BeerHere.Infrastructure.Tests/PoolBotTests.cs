using System.Diagnostics;
using BeerHere.Application.Pool;
using BeerHere.Domain.Pool;
using BeerHere.Domain.Users;
using Xunit;
using Xunit.Abstractions;

namespace BeerHere.Infrastructure.Tests;

public class PoolBotTests(ITestOutputHelper output)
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

    private static int Potted(BotShot choice, PoolBalls table)
    {
        var start = table.Clone();
        if (choice.CueX is { } x && choice.CueY is { } y) { start.Potted[0] = false; start.X[0] = x; start.Y[0] = y; }
        return PoolSimulator.Simulate(start, choice.Angle, choice.Power).Potted.Count(b => b != 0);
    }

    [Fact]
    public void A_straight_shot_at_a_pocket_is_found_and_pots_the_ball_on_the_hard_level()
    {
        // the ball sits straight in front of the side pocket with the cue ball behind it
        var table = Table((0, 100, 75), (1, 100, 30), (9, 40, 85));
        var situation = new BotSituation(table, PoolVariant.EightBall, PoolGroup.Solids, TableBroken: true, BallInHand.None);

        var potted = 0;
        for (var seed = 0; seed < 12; seed++) potted += Potted(PoolBot.Choose(situation, BotLevel.Hard, new Random(seed)), table) > 0 ? 1 : 0;

        Assert.True(potted >= 11, $"the hard level potted {potted} of 12");
    }

    [Fact]
    public void A_higher_level_pots_more_than_a_lower_one()
    {
        // a ball that needs a real aim: a cut towards a corner pocket
        var table = Table((0, 60, 70), (1, 120, 30), (9, 150, 85));
        var situation = new BotSituation(table, PoolVariant.EightBall, PoolGroup.Solids, true, BallInHand.None);

        int Rate(BotLevel level) => Enumerable.Range(0, 30).Count(seed => Potted(PoolBot.Choose(situation, level, new Random(seed)), table) > 0);
        var (easy, hard) = (Rate(BotLevel.Easy), Rate(BotLevel.Hard));
        output.WriteLine($"easy {easy}/30, hard {hard}/30");

        Assert.True(hard >= 24, $"hard {hard}/30");
        Assert.True(hard > easy, $"hard {hard} should beat easy {easy}");
    }

    [Fact]
    public void The_bot_only_goes_for_balls_it_may_hit_first()
    {
        // it has the solids, so it must not hit a stripe first: the foul would give the other player the cue ball in hand
        var table = Table((0, 50, 50), (3, 100, 50), (11, 100, 70));
        var situation = new BotSituation(table, PoolVariant.EightBall, PoolGroup.Solids, true, BallInHand.None);

        for (var seed = 0; seed < 10; seed++)
        {
            var choice = PoolBot.Choose(situation, BotLevel.Medium, new Random(seed));
            var shot = PoolSimulator.Simulate(table, choice.Angle, choice.Power);
            Assert.Equal(3, shot.FirstContact);
        }
    }

    [Fact]
    public void On_the_eight_it_picks_a_pocket_to_call_and_the_eight_is_its_target()
    {
        var table = Table((0, 60, 50), (8, 110, 40), (9, 40, 85));
        var situation = new BotSituation(table, PoolVariant.EightBall, PoolGroup.Solids, true, BallInHand.None);

        var choice = PoolBot.Choose(situation, BotLevel.Hard, new Random(1));

        Assert.NotNull(choice.CalledPocket);
        Assert.InRange(choice.CalledPocket!.Value, 0, 5);
        Assert.Equal(8, PoolSimulator.Simulate(table, choice.Angle, choice.Power).FirstContact);
    }

    [Fact]
    public void With_the_cue_ball_in_hand_it_places_it_somewhere_that_is_allowed()
    {
        var rack = PoolBalls.Rack();
        var breakShot = PoolBot.Choose(new BotSituation(rack, PoolVariant.EightBall, PoolGroup.None, TableBroken: false, BallInHand.Behind), BotLevel.Hard, new Random(2));
        Assert.True(rack.IsFreeSpot(breakShot.CueX!.Value, breakShot.CueY!.Value, behindLineOnly: true), "the break has to be from behind the line");
        Assert.Equal(1.0, breakShot.Power, 1);                                              // a hard break

        var table = Table((0, 20, 20), (1, 120, 40), (9, 150, 80));
        table.Potted[0] = true;                                                             // the cue ball was potted
        var inHand = PoolBot.Choose(new BotSituation(table, PoolVariant.EightBall, PoolGroup.None, true, BallInHand.Anywhere), BotLevel.Hard, new Random(3));
        Assert.NotNull(inHand.CueX);
        Assert.True(table.IsFreeSpot(inHand.CueX!.Value, inHand.CueY!.Value, behindLineOnly: false));
    }

    [Fact]
    public void In_nine_ball_it_always_hits_the_lowest_ball()
    {
        var table = Table((0, 50, 50), (2, 110, 50), (3, 120, 70), (9, 150, 30));
        var situation = new BotSituation(table, PoolVariant.NineBall, PoolGroup.None, true, BallInHand.None);

        for (var seed = 0; seed < 8; seed++)
        {
            var choice = PoolBot.Choose(situation, BotLevel.Medium, new Random(seed));
            Assert.Equal(2, PoolSimulator.Simulate(table, choice.Angle, choice.Power).FirstContact);
        }
    }

    [Theory]
    [InlineData(PoolVariant.EightBall, BotLevel.Hard, 11)]
    [InlineData(PoolVariant.EightBall, BotLevel.Medium, 12)]
    [InlineData(PoolVariant.NineBall, BotLevel.Hard, 13)]
    public void Two_computers_play_a_whole_game_without_a_single_illegal_move(PoolVariant variant, BotLevel level, int seed)
    {
        var (a, b) = (UserId.New(), UserId.New());
        var start = new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
        var game = PoolGame.Challenge(a, b, true, ShotClock.Daily(24), variant, 0, start);
        game.Accept(b, start);

        var random = new Random(seed);
        var clock = Stopwatch.StartNew();
        var shots = 0;
        var fouls = 0;
        var potted = 0;
        while (!game.IsFinished && shots < 400)
        {
            var player = game.TurnId!.Value;
            var choice = PoolBot.Choose(game, player, level, random, maxShots: 10);
            game.Shoot(player, choice.Angle, choice.Power, choice.CueX, choice.CueY, start.AddSeconds(5 * ++shots), choice.SpinSide, choice.SpinFollow, choice.CalledPocket);
            if (game.LastShotFoul is not null) fouls++;
            potted += game.LastShotPotted.Split(',', StringSplitOptions.RemoveEmptyEntries).Count(x => x != "0");
        }

        output.WriteLine($"{variant} {level}: {(game.IsFinished ? $"finished, {game.End}" : "not finished")} after {shots} shots, {fouls} fouls, {potted} balls potted, {clock.Elapsed.TotalSeconds:0.0}s");
        Assert.True(potted > 5, "the computers should pot balls");
        Assert.True(game.IsFinished, $"the game should end (it did not in {shots} shots)");
        Assert.True(shots < 400);
    }
}
