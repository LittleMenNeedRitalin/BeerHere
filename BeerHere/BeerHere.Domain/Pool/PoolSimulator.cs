using System.Globalization;
using System.Text;

namespace BeerHere.Domain.Pool;

/// <summary>The table: sizes are in centimetres. The playing surface is 200 by 100 with six pockets.</summary>
public static class PoolTable
{
    public const double Width = 200;
    public const double Height = 100;
    public const double Radius = 4.5;

    /// <summary>The fastest the cue ball can be hit, in centimetres per second.</summary>
    public const double MaxSpeed = 380;

    /// <summary>For the opening shot the cue ball must be placed behind this line.</summary>
    public const double KitchenX = Width / 4;

    /// <summary>The middle of each pocket and how close a ball centre must come to fall in.</summary>
    public static readonly (double X, double Y, double Capture)[] Pockets =
    [
        (0, 0, 9.5), (Width / 2, 0, 8.0), (Width, 0, 9.5),
        (0, Height, 9.5), (Width / 2, Height, 8.0), (Width, Height, 9.5),
    ];
}

/// <summary>
/// The sixteen balls on the table: 0 is the white cue ball, 1-7 are solids, 8 is the black eight and 9-15 are stripes.
/// A ball that has fallen into a pocket is marked as potted.
/// </summary>
public sealed class PoolBalls
{
    public const int Count = 16;

    public double[] X { get; } = new double[Count];
    public double[] Y { get; } = new double[Count];
    public bool[] Potted { get; } = new bool[Count];

    public PoolBalls Clone()
    {
        var copy = new PoolBalls();
        X.CopyTo(copy.X, 0);
        Y.CopyTo(copy.Y, 0);
        Potted.CopyTo(copy.Potted, 0);
        return copy;
    }

    /// <summary>The balls racked in a triangle at the far end, with the eight in the middle and the cue ball behind the line.</summary>
    public static PoolBalls Rack(PoolVariant variant = PoolVariant.EightBall) => variant == PoolVariant.NineBall ? RackNine() : RackEight();

    private static PoolBalls RackEight()
    {
        var balls = new PoolBalls();
        // one solid and one stripe in the back corners, the eight in the middle of the third row
        int[] order = [1, 9, 2, 10, 8, 3, 11, 4, 12, 5, 13, 6, 14, 15, 7];
        var dx = Math.Sqrt(3) * PoolTable.Radius + 0.02;
        var dy = 2 * PoolTable.Radius + 0.02;
        var index = 0;
        for (var row = 0; row < 5; row++)
            for (var i = 0; i <= row; i++)
            {
                var id = order[index++];
                balls.X[id] = PoolTable.Width * 0.75 + row * dx;
                balls.Y[id] = PoolTable.Height / 2 + (i - row / 2.0) * dy;
            }
        balls.X[0] = PoolTable.Width * 0.25;
        balls.Y[0] = PoolTable.Height / 2;
        return balls;
    }

    /// <summary>The nine balls in a diamond: the one at the front, the nine in the middle.</summary>
    private static PoolBalls RackNine()
    {
        var balls = new PoolBalls();
        for (var i = 10; i < Count; i++) balls.Potted[i] = true;   // only balls 1-9 are used
        int[][] rows = [[1], [2, 3], [4, 9, 5], [6, 7], [8]];
        var dx = Math.Sqrt(3) * PoolTable.Radius + 0.02;
        var dy = 2 * PoolTable.Radius + 0.02;
        for (var row = 0; row < rows.Length; row++)
            for (var i = 0; i < rows[row].Length; i++)
            {
                balls.X[rows[row][i]] = PoolTable.Width * 0.75 + row * dx;
                balls.Y[rows[row][i]] = PoolTable.Height / 2 + (i - (rows[row].Length - 1) / 2.0) * dy;
            }
        balls.X[0] = PoolTable.Width * 0.25;
        balls.Y[0] = PoolTable.Height / 2;
        return balls;
    }

    /// <summary>Puts a ball back on the foot spot (or as near behind it as there is room), for the nine that fell on a foul.</summary>
    public void Respot(int ball)
    {
        Potted[ball] = false;
        for (var x = PoolTable.Width * 0.75; x <= PoolTable.Width - PoolTable.Radius; x += 0.5)
        {
            var free = true;
            for (var i = 0; i < Count && free; i++)
                if (i != ball && !Potted[i] && (X[i] - x) * (X[i] - x) + (Y[i] - PoolTable.Height / 2) * (Y[i] - PoolTable.Height / 2) < 4 * PoolTable.Radius * PoolTable.Radius) free = false;
            if (!free) continue;
            X[ball] = x;
            Y[ball] = PoolTable.Height / 2;
            return;
        }
        X[ball] = PoolTable.Width - PoolTable.Radius;   // a crowded table: the cushion end
        Y[ball] = PoolTable.Height / 2;
    }

    public bool AllPotted(IEnumerable<int> ids) => ids.All(id => Potted[id]);

    /// <summary>Whether a cue ball placed here would be on the cloth and clear of the other balls.</summary>
    public bool IsFreeSpot(double x, double y, bool behindLineOnly)
    {
        const double margin = PoolTable.Radius;
        if (x < margin || x > PoolTable.Width - margin || y < margin || y > PoolTable.Height - margin) return false;
        if (behindLineOnly && x > PoolTable.KitchenX) return false;
        for (var i = 1; i < Count; i++)
            if (!Potted[i] && Math.Sqrt((X[i] - x) * (X[i] - x) + (Y[i] - y) * (Y[i] - y)) < 2 * PoolTable.Radius) return false;
        return true;
    }

    // ---- Saved as text: "x,y" per ball, or "p" for a ball in a pocket ----

    public string Serialize()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < Count; i++)
        {
            if (i > 0) sb.Append(';');
            if (Potted[i]) sb.Append('p');
            else sb.Append(X[i].ToString("0.##", CultureInfo.InvariantCulture)).Append(',').Append(Y[i].ToString("0.##", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    public static PoolBalls Parse(string text)
    {
        var balls = new PoolBalls();
        var parts = text.Split(';');
        for (var i = 0; i < Count; i++)
        {
            if (parts[i] == "p") { balls.Potted[i] = true; continue; }
            var xy = parts[i].Split(',');
            balls.X[i] = double.Parse(xy[0], CultureInfo.InvariantCulture);
            balls.Y[i] = double.Parse(xy[1], CultureInfo.InvariantCulture);
        }
        return balls;
    }
}

/// <summary>One sound-worthy thing in a shot. Type: 0 balls hit, 1 a ball hit the cushion, 2 a ball fell in a pocket.</summary>
public readonly record struct ShotEvent(int Frame, int Type, int A, int B, int Strength);

/// <summary>What happened in one shot: where every ball was, frame by frame, and who touched whom.</summary>
public sealed class ShotSimulation
{
    public const int FramesPerSecond = 30;

    public required PoolBalls Final { get; init; }

    /// <summary>For each frame, x and y in tenths of a centimetre for all 16 balls (-1 when the ball is in a pocket).</summary>
    public required List<int[]> Frames { get; init; }
    public required List<ShotEvent> Events { get; init; }

    /// <summary>The first ball the cue ball touched, or null if it touched none.</summary>
    public int? FirstContact { get; init; }

    /// <summary>The balls that fell in, in the order they fell.</summary>
    public required List<int> Potted { get; init; }

    /// <summary>After the cue ball touched a ball, did any ball reach a cushion or fall in a pocket?</summary>
    public bool ReachedCushionAfterContact { get; init; }

    /// <summary>Which pocket (0-5) a ball fell into, or null if it did not.</summary>
    public int? PocketOf(int ball) => Events.Where(e => e.Type == 2 && e.A == ball).Select(e => (int?)e.B).FirstOrDefault();
}

/// <summary>
/// The physics of one shot: balls roll and slow down, bounce off each other and the cushions and fall into pockets.
/// It is run on the server so both players always see exactly the same thing.
/// </summary>
public static class PoolSimulator
{
    private const double Dt = 1.0 / 480;
    private const int StepsPerFrame = 480 / ShotSimulation.FramesPerSecond;
    private const int MaxSteps = 480 * 30;

    private const double BallBounce = 0.96;
    private const double CushionBounce = 0.72;
    private const double CushionGrip = 0.97;
    private const double RollingDrag = 45;     // cm/s^2, the cloth
    private const double SpeedDrag = 0.25;     // 1/s, the faster the ball the more it is slowed
    private const double StopSpeed = 3;
    private const double FollowGain = 0.6;      // how much of the speed topspin or backspin adds after the cue ball hits a ball
    private const double SideGain = 0.35;       // how much sidespin changes the way the cue ball leaves a cushion
    private const double Squirt = 0.015;        // sidespin pushes the cue ball a little the other way (radians)

    /// <summary>
    /// Hits the cue ball at the given angle (radians, 0 = towards the right) and power (0 to 1) and plays the shot out.
    /// Spin is where on the cue ball it is hit, from -1 to 1: <paramref name="spinFollow"/> is up (topspin, the cue ball follows on after
    /// hitting a ball) or down (backspin, it comes back), and <paramref name="spinSide"/> is right (+) or left (-), which changes how it
    /// leaves a cushion.
    /// </summary>
    public static ShotSimulation Simulate(PoolBalls start, double angle, double power, double spinSide = 0, double spinFollow = 0)
    {
        spinSide = Math.Clamp(double.IsFinite(spinSide) ? spinSide : 0, -1, 1);
        var follow = Math.Clamp(double.IsFinite(spinFollow) ? spinFollow : 0, -1, 1);
        var side = spinSide;
        angle -= spinSide * Squirt;

        var x = (double[])start.X.Clone();
        var y = (double[])start.Y.Clone();
        var potted = (bool[])start.Potted.Clone();
        var vx = new double[PoolBalls.Count];
        var vy = new double[PoolBalls.Count];
        var speed = Math.Clamp(power, 0, 1) * PoolTable.MaxSpeed;
        vx[0] = Math.Cos(angle) * speed;
        vy[0] = Math.Sin(angle) * speed;

        var frames = new List<int[]> { Snapshot(x, y, potted) };
        var events = new List<ShotEvent>();
        var pottedOrder = new List<int>();
        int? firstContact = null;
        var cushionAfterContact = false;
        var r2 = 2 * PoolTable.Radius;

        for (var step = 1; step <= MaxSteps; step++)
        {
            var anyMoving = false;
            for (var i = 0; i < PoolBalls.Count; i++)
            {
                if (potted[i]) continue;
                var v = Math.Sqrt(vx[i] * vx[i] + vy[i] * vy[i]);
                if (v <= 0) continue;
                var slowed = v - (RollingDrag + SpeedDrag * v) * Dt;
                if (slowed < StopSpeed) { vx[i] = vy[i] = 0; continue; }
                vx[i] *= slowed / v;
                vy[i] *= slowed / v;
                x[i] += vx[i] * Dt;
                y[i] += vy[i] * Dt;
                anyMoving = true;
            }

            // balls against balls
            for (var i = 0; i < PoolBalls.Count; i++)
            {
                if (potted[i]) continue;
                for (var j = i + 1; j < PoolBalls.Count; j++)
                {
                    if (potted[j]) continue;
                    double dx = x[j] - x[i], dy = y[j] - y[i];
                    var d2 = dx * dx + dy * dy;
                    if (d2 >= r2 * r2 || d2 == 0) continue;
                    var d = Math.Sqrt(d2);
                    double nx = dx / d, ny = dy / d;
                    var push = (r2 - d) / 2;
                    x[i] -= nx * push; y[i] -= ny * push;
                    x[j] += nx * push; y[j] += ny * push;

                    var closing = (vx[i] - vx[j]) * nx + (vy[i] - vy[j]) * ny;
                    if (closing <= 0) continue;
                    double cueSpeed = Math.Sqrt(vx[0] * vx[0] + vy[0] * vy[0]), cueDx = cueSpeed > 0 ? vx[0] / cueSpeed : 0, cueDy = cueSpeed > 0 ? vy[0] / cueSpeed : 0;
                    var impulse = (1 + BallBounce) * closing / 2;
                    vx[i] -= impulse * nx; vy[i] -= impulse * ny;
                    vx[j] += impulse * nx; vy[j] += impulse * ny;
                    if (i == 0 && follow != 0)
                    {
                        // topspin makes the cue ball roll on after the hit and backspin pulls it back, along the way it was going
                        vx[0] += follow * FollowGain * closing * cueDx;
                        vy[0] += follow * FollowGain * closing * cueDy;
                        follow = 0;
                    }
                    anyMoving = true;
                    events.Add(new ShotEvent(frames.Count, 0, i, j, Strength(closing)));
                    if (firstContact is null && (i == 0 || j == 0)) firstContact = i == 0 ? j : i;
                }
            }

            for (var i = 0; i < PoolBalls.Count; i++)
            {
                if (potted[i]) continue;

                // pockets first, so a ball rolling into a corner is not bounced away
                var pocket = PocketAt(x[i], y[i]);
                if (pocket >= 0)
                {
                    potted[i] = true;
                    vx[i] = vy[i] = 0;
                    pottedOrder.Add(i);
                    events.Add(new ShotEvent(frames.Count, 2, i, pocket, 60));
                    if (firstContact is not null) cushionAfterContact = true;
                    anyMoving = true;
                    continue;
                }

                var hit = 0.0;
                bool hitSideWall = false, hitEndWall = false;
                double beforeX = vx[i], beforeY = vy[i];
                if (x[i] < PoolTable.Radius) { x[i] = PoolTable.Radius; hit = Math.Max(hit, Bounce(ref vx[i], ref vy[i])); hitSideWall = true; }
                else if (x[i] > PoolTable.Width - PoolTable.Radius) { x[i] = PoolTable.Width - PoolTable.Radius; hit = Math.Max(hit, Bounce(ref vx[i], ref vy[i])); hitSideWall = true; }
                if (y[i] < PoolTable.Radius) { y[i] = PoolTable.Radius; hit = Math.Max(hit, Bounce(ref vy[i], ref vx[i])); hitEndWall = true; }
                else if (y[i] > PoolTable.Height - PoolTable.Radius) { y[i] = PoolTable.Height - PoolTable.Radius; hit = Math.Max(hit, Bounce(ref vy[i], ref vx[i])); hitEndWall = true; }
                if (hit > 0 && i == 0 && side != 0)
                {
                    // sidespin changes the way the cue ball leaves the cushion: it is kicked along the cushion, towards the side it is spinning
                    var travel = Math.Sqrt(beforeX * beforeX + beforeY * beforeY);
                    if (travel > 0)
                    {
                        double perpX = -beforeY / travel, perpY = beforeX / travel;    // to the right of the way it was going
                        if (hitSideWall) vy[0] += side * SideGain * hit * Math.Sign(perpY);
                        if (hitEndWall) vx[0] += side * SideGain * hit * Math.Sign(perpX);
                    }
                    side *= 0.5;
                }
                if (hit > 0)
                {
                    if (hit > 8) events.Add(new ShotEvent(frames.Count, 1, i, -1, Strength(hit)));
                    if (firstContact is not null) cushionAfterContact = true;
                }
            }

            if (step % StepsPerFrame == 0) frames.Add(Snapshot(x, y, potted));
            if (!anyMoving) break;
        }

        // the last frame is where everything came to rest
        var final = new PoolBalls();
        for (var i = 0; i < PoolBalls.Count; i++)
        {
            final.Potted[i] = potted[i];
            final.X[i] = Math.Round(x[i], 2);
            final.Y[i] = Math.Round(y[i], 2);
        }
        frames.Add(Snapshot(final.X, final.Y, potted));

        return new ShotSimulation
        {
            Final = final, Frames = frames, Events = events, FirstContact = firstContact,
            Potted = pottedOrder, ReachedCushionAfterContact = cushionAfterContact,
        };
    }

    /// <summary>Reverses the speed into the cushion (and slows the sliding along it). Returns how hard the ball hit.</summary>
    private static double Bounce(ref double normal, ref double along)
    {
        var hit = Math.Abs(normal);
        normal = -normal * CushionBounce;
        along *= CushionGrip;
        return hit;
    }

    private static int PocketAt(double x, double y)
    {
        for (var p = 0; p < PoolTable.Pockets.Length; p++)
        {
            var (px, py, capture) = PoolTable.Pockets[p];
            if ((x - px) * (x - px) + (y - py) * (y - py) < capture * capture) return p;
        }
        return -1;
    }

    private static int Strength(double speed) => (int)Math.Clamp(speed / PoolTable.MaxSpeed * 100, 1, 100);

    private static int[] Snapshot(double[] x, double[] y, bool[] potted)
    {
        var frame = new int[PoolBalls.Count * 2];
        for (var i = 0; i < PoolBalls.Count; i++)
        {
            frame[i * 2] = potted[i] ? -1 : (int)Math.Round(x[i] * 10);
            frame[i * 2 + 1] = potted[i] ? -1 : (int)Math.Round(y[i] * 10);
        }
        return frame;
    }
}
