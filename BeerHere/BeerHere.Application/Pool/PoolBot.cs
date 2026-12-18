using BeerHere.Domain.Pool;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Pool;

/// <summary>How well the computer plays. A higher level aims more exactly, thinks about more shots and picks the best of them.</summary>
public enum BotLevel { Easy = 0, Medium = 1, Hard = 2 }

/// <summary>The shot the computer has chosen, with everything the game needs to play it.</summary>
/// <summary>What the computer needs to know to choose: the balls and the state of the game.</summary>
public sealed record BotSituation(PoolBalls Balls, PoolVariant Variant, PoolGroup Group, bool TableBroken, BallInHand InHand)
{
    public static BotSituation Of(PoolGame game, UserId player) => new(game.CurrentBalls, game.Variant, game.GroupOf(player), game.TableBroken, game.BallInHand);
}

public sealed record BotShot(double Angle, double Power, double? CueX, double? CueY, double SpinSide, double SpinFollow, int? CalledPocket, double Score);

/// <summary>
/// The computer opponent. It lines up shots the way a person does (the ball to hit, the pocket to send it to, where to aim so it goes
/// there), then tries each one in the same physics as the real game, scores what happened by the real rules, and plays the best.
/// Lower levels aim less exactly.
/// </summary>
public static class PoolBot
{
    /// <summary>The user id the computer plays as.</summary>
    public static readonly UserId BotId = User.BotId;

    private static readonly (double X, double Y)[] AimPoints =
    [
        (2.5, 2.5), (PoolTable.Width / 2, 1.0), (PoolTable.Width - 2.5, 2.5),
        (2.5, PoolTable.Height - 2.5), (PoolTable.Width / 2, PoolTable.Height - 1.0), (PoolTable.Width - 2.5, PoolTable.Height - 2.5),
    ];

    /// <summary>
    /// Chooses a shot for the player whose turn it is. <paramref name="maxShots"/> limits how many shots are tried (more is better and slower).
    /// </summary>
    public static BotShot Choose(PoolGame game, UserId player, BotLevel level, Random random, int maxShots = 0) =>
        Choose(BotSituation.Of(game, player), level, random, maxShots);

    public static BotShot Choose(BotSituation game, BotLevel level, Random random, int maxShots = 0)
    {
        var (angleNoise, powerNoise, budget, pickFromBest) = level switch
        {
            BotLevel.Easy => (0.045, 0.22, 14, 3),
            BotLevel.Medium => (0.012, 0.09, 30, 2),
            _ => (0.0012, 0.03, 110, 1),
        };
        if (maxShots > 0) budget = Math.Min(budget, maxShots);

        var balls = game.Balls;
        var group = game.Group;
        var mustCall = PoolRules.MustCallPocket(game.Variant, balls, group, game.TableBroken);
        var targets = Targets(game, balls, group);

        // where the cue ball can be put, if it is in hand
        var spots = new List<(double X, double Y)?>();
        if (game.InHand == BallInHand.None && !balls.Potted[0]) spots.Add(null);
        else spots.AddRange(Placements(game, balls, targets));

        var candidates = new List<(double? X, double? Y, double Angle, double Power, int? Pocket, double Cost)>();
        foreach (var spot in spots)
        {
            var table = balls.Clone();
            if (spot is { } s) { table.Potted[0] = false; table.X[0] = s.X; table.Y[0] = s.Y; }
            candidates.AddRange(Lines(table, targets, game.TableBroken).Select(l => (spot?.X, (double?)spot?.Y, l.Angle, l.Power, (int?)l.Pocket, l.Cost)));
        }
        if (candidates.Count == 0)   // nothing lines up: hit the nearest legal ball, softly
        {
            foreach (var spot in spots)
            {
                var table = balls.Clone();
                if (spot is { } s) { table.Potted[0] = false; table.X[0] = s.X; table.Y[0] = s.Y; }
                foreach (var t in targets.Take(3))
                    candidates.Add((spot?.X, spot?.Y, Math.Atan2(table.Y[t] - table.Y[0], table.X[t] - table.X[0]), 0.45, null, 1000));
            }
        }

        var scored = new List<BotShot>();
        foreach (var c in candidates.OrderBy(c => c.Cost).Take(budget))
        {
            var angle = c.Angle + (random.NextDouble() * 2 - 1) * angleNoise;
            var power = Math.Clamp(c.Power * (1 + (random.NextDouble() * 2 - 1) * powerNoise), 0.12, 1.0);
            var table = balls.Clone();
            if (c.X is { } x && c.Y is { } y) { table.Potted[0] = false; table.X[0] = x; table.Y[0] = y; }
            var called = mustCall ? c.Pocket ?? NearestPocket(table, targets) : (int?)null;

            var shot = PoolSimulator.Simulate(table, angle, power);
            var judgement = PoolRules.Judge(game.Variant, table, group, game.TableBroken, shot, called);
            scored.Add(new BotShot(angle, power, c.X, c.Y, 0, 0, called, Score(game, judgement, shot, group)));
        }

        if (scored.Count == 0) return new BotShot(0, 0.5, null, null, 0, 0, mustCall ? 0 : null, -1e9);
        var best = scored.OrderByDescending(s => s.Score).Take(pickFromBest).ToList();
        return best[random.Next(best.Count)];
    }

    // ---- What to hit ----

    /// <summary>The balls the player may hit first.</summary>
    private static List<int> Targets(BotSituation game, PoolBalls balls, PoolGroup group)
    {
        if (game.Variant == PoolVariant.NineBall)
            return [Enumerable.Range(1, 9).First(b => !balls.Potted[b])];

        if (group == PoolGroup.None)
            return Enumerable.Range(1, 15).Where(b => b != PoolRules.EightBall && !balls.Potted[b]).ToList();
        var own = PoolRules.BallsOf(group).Where(b => !balls.Potted[b]).ToList();
        return own.Count > 0 ? own : [PoolRules.EightBall];
    }

    // ---- Where to put the cue ball when it is in hand ----

    private static List<(double X, double Y)?> Placements(BotSituation game, PoolBalls balls, List<int> targets)
    {
        var result = new List<(double X, double Y)?>();
        void Try(double x, double y)
        {
            if (balls.IsFreeSpot(x, y, game.InHand == BallInHand.Behind)) result.Add((x, y));
        }

        if (!game.TableBroken)
        {
            Try(PoolTable.Width * 0.2, PoolTable.Height * 0.5);
            Try(PoolTable.Width * 0.22, PoolTable.Height * 0.3);
            Try(PoolTable.Width * 0.22, PoolTable.Height * 0.7);
            return result;
        }

        // behind the ball on the line to a pocket, which is how a person lines up a shot
        foreach (var t in targets.OrderBy(t => t).Take(6))
            foreach (var (px, py) in AimPoints)
            {
                double dx = px - balls.X[t], dy = py - balls.Y[t], len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1) continue;
                var spot = (X: balls.X[t] - dx / len * 28, Y: balls.Y[t] - dy / len * 28);
                if (balls.IsFreeSpot(spot.X, spot.Y, false)) result.Add(spot);
            }
        Try(PoolTable.Width * 0.5, PoolTable.Height * 0.5);
        Try(PoolTable.Width * 0.3, PoolTable.Height * 0.5);
        return result.Take(24).ToList();
    }

    // ---- Lining up shots ----

    private sealed record Line(double Angle, double Power, int Pocket, double Cost);

    /// <summary>
    /// For each ball it may hit and each pocket: where the cue ball has to be when it touches the ball for it to go into the pocket,
    /// and whether the way there is clear. The best few come first.
    /// </summary>
    private static IEnumerable<Line> Lines(PoolBalls table, List<int> targets, bool tableBroken)
    {
        var lines = new List<Line>();
        double cx = table.X[0], cy = table.Y[0];

        if (!tableBroken && targets.Count > 1)
        {
            // the opening shot: into the front of the rack, hard
            var head = targets.OrderBy(t => Math.Abs(table.Y[t] - PoolTable.Height / 2)).ThenBy(t => table.X[t]).First();
            foreach (var wobble in new[] { 0.0, -0.02, 0.02, -0.04, 0.04 })
                lines.Add(new Line(Math.Atan2(table.Y[head] - cy, table.X[head] - cx) + wobble, 1.0, 0, Math.Abs(wobble) * 100));
            return lines;
        }

        foreach (var t in targets)
            for (var p = 0; p < AimPoints.Length; p++)
            {
                var (px, py) = AimPoints[p];
                double ux = px - table.X[t], uy = py - table.Y[t], toPocket = Math.Sqrt(ux * ux + uy * uy);
                if (toPocket < 1) continue;
                ux /= toPocket; uy /= toPocket;

                // the cue ball has to touch the ball at a point on the line from the pocket through the ball
                double gx = table.X[t] - ux * 2 * PoolTable.Radius, gy = table.Y[t] - uy * 2 * PoolTable.Radius;
                double dx = gx - cx, dy = gy - cy, toGhost = Math.Sqrt(dx * dx + dy * dy);
                if (toGhost < 1 || gx < PoolTable.Radius || gx > PoolTable.Width - PoolTable.Radius || gy < PoolTable.Radius || gy > PoolTable.Height - PoolTable.Radius) continue;

                var cut = (dx / toGhost) * ux + (dy / toGhost) * uy;   // 1 is straight on, 0 is a right angle
                if (cut < 0.3) continue;                                // too thin to be worth trying
                if (Blocked(table, cx, cy, gx, gy, t, ignoreCue: true) || Blocked(table, table.X[t], table.Y[t], px, py, t, ignoreCue: false)) continue;

                // enough speed to carry the object ball to the pocket (it leaves with about the share of the cue ball's speed that points at the pocket),
                // and for the cue ball to get to the ball first: the cloth slows it down (PoolTable.RollingDeceleration) and a sliding start costs it a fifth of its speed
                var needed = Math.Sqrt(2 * PoolTable.RollingDeceleration * toPocket) / 0.78 / Math.Max(cut, 0.35) * 1.1 + 20;   // the object ball starts out sliding, which costs it a fifth of its speed too
                var speed = Math.Sqrt(needed * needed + 2 * PoolTable.RollingDeceleration * toGhost) / 0.8;
                var power = Math.Clamp(PoolTable.PowerFor(speed), 0.2, 1.0);
                var cost = toGhost + toPocket + (1 - cut) * 120;
                lines.Add(new Line(Math.Atan2(dy, dx), power, p, cost));
                lines.Add(new Line(Math.Atan2(dy, dx), Math.Min(1.0, power * 1.3), p, cost + 3));
            }
        // The balls rub against each other, which throws the object ball a touch off the line: a player learns to aim a little to one side.
        // The best few lines are tried with a small range of aims, and the real physics decides which one goes in.
        var ordered = lines.OrderBy(l => l.Cost).ToList();
        foreach (var best in ordered.Take(8).ToList())
            foreach (var off in new[] { -0.010, -0.008, -0.006, -0.004, -0.002, 0.002, 0.004, 0.006, 0.008, 0.010 })
                ordered.Add(best with { Angle = best.Angle + off, Cost = best.Cost + 2 });
        return ordered.OrderBy(l => l.Cost);
    }

    /// <summary>Whether another ball is in the way of a ball going from one point to another.</summary>
    private static bool Blocked(PoolBalls table, double x0, double y0, double x1, double y1, int ignoreBall, bool ignoreCue)
    {
        double dx = x1 - x0, dy = y1 - y0, len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 0.01) return false;
        for (var i = 0; i < PoolBalls.Count; i++)
        {
            if (table.Potted[i] || i == ignoreBall || (ignoreCue && i == 0)) continue;
            // the point on the path closest to the other ball
            var t = Math.Clamp(((table.X[i] - x0) * dx + (table.Y[i] - y0) * dy) / (len * len), 0, 1);
            var d = Math.Sqrt(Math.Pow(table.X[i] - (x0 + dx * t), 2) + Math.Pow(table.Y[i] - (y0 + dy * t), 2));
            if (d < 2 * PoolTable.Radius - 0.3) return true;
        }
        return false;
    }

    private static int NearestPocket(PoolBalls table, List<int> targets)
    {
        var t = targets.FirstOrDefault(8);
        return Enumerable.Range(0, AimPoints.Length).MinBy(p => Math.Pow(AimPoints[p].X - table.X[t], 2) + Math.Pow(AimPoints[p].Y - table.Y[t], 2));
    }

    // ---- How good was it ----

    /// <summary>Wins and good pots score high, fouls and giving the other player a way in score low.</summary>
    private static double Score(BotSituation game, ShotJudgement judgement, ShotSimulation shot, PoolGroup group)
    {
        if (judgement.Verdict == ShotVerdict.ShooterWins) return 10_000;
        if (judgement.Verdict == ShotVerdict.ShooterLoses) return -10_000;
        if (judgement.Rerack) return -50;

        var potted = shot.Potted.Where(b => b != 0 && b != PoolRules.EightBall).ToList();
        var own = game.Variant == PoolVariant.NineBall
            ? potted.Count
            : potted.Count(b => group == PoolGroup.None || PoolRules.GroupOf(b) == group);
        var theirs = potted.Count - own;

        if (judgement.Foul) return -500 - (shot.Potted.Contains(0) ? 100 : 0) + own * 40;

        var score = own * 200 - theirs * 70 + (judgement.KeepsTurn ? 120 : 0);
        // not much risk in a safe shot, but it is worth nothing
        if (own == 0) score -= 20;
        return score;
    }
}
