using System.Globalization;
using System.Text;

namespace BeerHere.Domain.Pool;

/// <summary>The table: sizes are in centimetres. The playing surface is 200 by 100 with six pockets.</summary>
public static class PoolTable
{
    public const double Width = 200;
    public const double Height = 100;
    public const double Radius = 4.5;

    /// <summary>The fastest the cue ball can be hit (a hard break), in centimetres per second.</summary>
    public const double MaxSpeed = 1500;

    /// <summary>How fast a rolling ball slows down, in cm/s^2.</summary>
    public const double RollingDeceleration = 37;

    /// <summary>
    /// How fast the cue ball leaves for a given power (0 to 1). The power bar is bent so that the soft half of it is used for the shots a table
    /// needs most (a ball that rolls three metres at a medium hit needs a fine touch), and the top is a real break.
    /// </summary>
    public static double SpeedFor(double power) => MaxSpeed * Math.Pow(Math.Clamp(power, 0, 1), 1.6);

    /// <summary>The power that gives a speed (the other way round of <see cref="SpeedFor"/>).</summary>
    public static double PowerFor(double speed) => Math.Pow(Math.Clamp(speed / MaxSpeed, 0, 1), 1 / 1.6);

    /// <summary>For the opening shot the cue ball must be placed behind this line.</summary>
    public const double KitchenX = Width / 4;

    /// <summary>The middle of each pocket and how close a ball centre must come to fall in.</summary>
    public static readonly (double X, double Y, double Capture)[] Pockets =
    [
        (0, 0, 7.0), (Width / 2, 0, 5.6), (Width, 0, 7.0),
        (0, Height, 7.0), (Width / 2, Height, 5.6), (Width, Height, 7.0),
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
        var dx = Math.Sqrt(3) * PoolTable.Radius + 0.16;
        var dy = 2 * PoolTable.Radius + 0.16;
        var index = 0;
        for (var row = 0; row < 5; row++)
            for (var i = 0; i <= row; i++)
            {
                var id = order[index++];
                // a real rack is never perfectly tight: the balls sit a hair off their spots, which is what makes a break scatter
                balls.X[id] = PoolTable.Width * 0.75 + row * dx + 0.06 * Math.Sin(id * 12.9898);
                balls.Y[id] = PoolTable.Height / 2 + (i - row / 2.0) * dy + 0.06 * Math.Sin(id * 78.233);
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
    public const int FramesPerSecond = 60;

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
/// The physics of one shot, the way real pool works: every ball has a speed and a spin (in all three directions), the cloth grips a sliding ball
/// until it rolls, balls bounce off each other with a little friction (so a cut ball is thrown a touch off the line), and a cushion
/// catches a spinning ball by its edge so sidespin, topspin and backspin all change how it leaves the cushion.
/// The models and numbers come from the published billiards physics (Alciatore's ball-ball and cue-strike work, Han's 2005 cushion model,
/// and the values the open-source pooltool uses): sliding friction 0.2, ball-ball restitution 0.95, cushion restitution 0.85 and friction 0.2.
/// It runs on the server so both players always see exactly the same thing.
/// </summary>
public static class PoolSimulator
{
    private const double Dt = 1.0 / 960;
    private const int StepsPerFrame = 960 / ShotSimulation.FramesPerSecond;
    private const int MaxSteps = 960 * 25;

    private const double R = PoolTable.Radius;
    private const double G = 981;                 // cm/s^2
    private const double SlidingFriction = 0.2;   // cloth against a sliding ball
    private const double RollingFriction = PoolTable.RollingDeceleration / G;   // a rolling ball slowly loses speed
    private const double SpinDecel = 240;         // rad/s^2, how fast spin about the vertical axis dies out
    private const double BallRestitution = 0.95;
    private const double CushionRestitution = 0.85;
    private const double CushionFriction = 0.2;
    private const double SinCushionAngle = 0.27;  // where on the ball the cushion catches it (cushion height 1.27 radii)
    private const double CosCushionAngle = 0.96286;
    private const double StopSpeed = 2.0;
    private const double Squirt = 0.015;          // sidespin pushes the cue ball a little the other way (radians)
    private const double MaxOffset = 0.6;         // how far from the centre the cue can hit, in radii

    /// <summary>
    /// Hits the cue ball at the given angle (radians, 0 = towards the right) and power (0 to 1) and plays the shot out.
    /// Spin is where on the cue ball it is hit, from -1 to 1: <paramref name="spinFollow"/> is up (topspin, the cue ball follows on after
    /// hitting a ball) or down (backspin, it comes back), and <paramref name="spinSide"/> is right (+) or left (-).
    /// </summary>
    public static ShotSimulation Simulate(PoolBalls start, double angle, double power, double spinSide = 0, double spinFollow = 0)
    {
        spinSide = Math.Clamp(double.IsFinite(spinSide) ? spinSide : 0, -1, 1);
        spinFollow = Math.Clamp(double.IsFinite(spinFollow) ? spinFollow : 0, -1, 1);
        var len = Math.Sqrt(spinSide * spinSide + spinFollow * spinFollow);
        if (len > 1) { spinSide /= len; spinFollow /= len; }   // the cue cannot hit outside the ball
        angle -= spinSide * Squirt;

        var x = (double[])start.X.Clone();
        var y = (double[])start.Y.Clone();
        var potted = (bool[])start.Potted.Clone();
        var vx = new double[PoolBalls.Count];
        var vy = new double[PoolBalls.Count];
        var wx = new double[PoolBalls.Count];
        var wy = new double[PoolBalls.Count];
        var wz = new double[PoolBalls.Count];

        // The cue strike. The table is drawn with y downwards, so it is mirrored; the physics is the same in a mirror, only the sign of the sidespin turns.
        var aSide = spinSide * MaxOffset * R;      // how far right of the centre (as seen on the screen)
        var bUp = spinFollow * MaxOffset * R;      // how far above the centre
        var centred = PoolTable.SpeedFor(power);
        var launch = centred;   // the power is the speed the ball leaves at, whatever the spin (in a real game the player just strokes harder)
        double ux = Math.Cos(angle), uy = Math.Sin(angle);
        vx[0] = ux * launch;
        vy[0] = uy * launch;
        var inertia = 0.4 * R * R;
        // top/back spin turns the ball about the horizontal axis across its path; sidespin about the vertical axis
        wx[0] = -uy * launch * bUp / inertia;
        wy[0] = ux * launch * bUp / inertia;
        wz[0] = -launch * aSide / inertia;

        var frames = new List<int[]> { Snapshot(x, y, potted) };
        var events = new List<ShotEvent>();
        var pottedOrder = new List<int>();
        int? firstContact = null;
        var cushionAfterContact = false;
        var diameter = 2 * R;

        for (var step = 1; step <= MaxSteps; step++)
        {
            var anyMoving = false;
            for (var i = 0; i < PoolBalls.Count; i++)
            {
                if (potted[i]) continue;
                if (Advance(ref x[i], ref y[i], ref vx[i], ref vy[i], ref wx[i], ref wy[i], ref wz[i])) anyMoving = true;
            }

            // balls against balls: a few passes so a cluster (the break) settles in one step
            for (var pass = 0; pass < 24; pass++)
            {
                var touched = false;
                for (var i = 0; i < PoolBalls.Count; i++)
                {
                    if (potted[i]) continue;
                    for (var j = i + 1; j < PoolBalls.Count; j++)
                    {
                        if (potted[j]) continue;
                        double dx = x[j] - x[i], dy = y[j] - y[i];
                        var d2 = dx * dx + dy * dy;
                        if (d2 >= diameter * diameter || d2 == 0) continue;
                        var moving = vx[i] != 0 || vy[i] != 0 || vx[j] != 0 || vy[j] != 0;
                        var d = Math.Sqrt(d2);
                        double nx = dx / d, ny = dy / d;
                        var push = (diameter - d) / 2;
                        x[i] -= nx * push; y[i] -= ny * push;
                        x[j] += nx * push; y[j] += ny * push;
                        var closing = (vx[i] - vx[j]) * nx + (vy[i] - vy[j]) * ny;
                        if (closing <= 0.01 || !moving) continue;
                        BallBall(i, j, nx, ny, closing, vx, vy, wz);
                        touched = anyMoving = true;
                        if (closing > 6) events.Add(new ShotEvent(frames.Count, 0, i, j, Strength(closing)));   // no click for balls that just settle against each other
                        if (firstContact is null && (i == 0 || j == 0)) firstContact = i == 0 ? j : i;
                    }
                }
                if (!touched) break;
            }

            for (var i = 0; i < PoolBalls.Count; i++)
            {
                if (potted[i]) continue;

                // pockets first, so a ball rolling into a corner is not bounced away
                var pocket = PocketAt(x[i], y[i]);
                if (pocket >= 0)
                {
                    potted[i] = true;
                    vx[i] = vy[i] = wx[i] = wy[i] = wz[i] = 0;
                    pottedOrder.Add(i);
                    events.Add(new ShotEvent(frames.Count, 2, i, pocket, 60));
                    if (firstContact is not null) cushionAfterContact = true;
                    anyMoving = true;
                    continue;
                }

                var hit = 0.0;
                if (x[i] < R) { x[i] = R; hit = Math.Max(hit, Cushion(-1, 0, ref vx[i], ref vy[i], ref wx[i], ref wy[i], ref wz[i])); }
                else if (x[i] > PoolTable.Width - R) { x[i] = PoolTable.Width - R; hit = Math.Max(hit, Cushion(1, 0, ref vx[i], ref vy[i], ref wx[i], ref wy[i], ref wz[i])); }
                if (y[i] < R) { y[i] = R; hit = Math.Max(hit, Cushion(0, -1, ref vx[i], ref vy[i], ref wx[i], ref wy[i], ref wz[i])); }
                else if (y[i] > PoolTable.Height - R) { y[i] = PoolTable.Height - R; hit = Math.Max(hit, Cushion(0, 1, ref vx[i], ref vy[i], ref wx[i], ref wy[i], ref wz[i])); }
                if (hit > 0)
                {
                    anyMoving = true;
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

    /// <summary>
    /// Moves one ball on the cloth for one step. A ball that is sliding (the cloth moves differently from the ball's surface) is slowed by friction
    /// while its spin changes, until it grips and rolls; a rolling ball only slowly loses speed. Returns whether the ball is still moving.
    /// </summary>
    private static bool Advance(ref double x, ref double y, ref double vx, ref double vy, ref double wx, ref double wy, ref double wz)
    {
        var remaining = Dt;
        var moved = false;

        // spin about the vertical axis dies out by itself
        if (wz != 0)
        {
            var decay = SpinDecel * Dt;
            wz = Math.Abs(wz) <= decay ? 0 : wz - Math.Sign(wz) * decay;
        }

        // the velocity of the ball's lowest point against the cloth
        double ux = vx - R * wy, uy = vy + R * wx;
        var slip = Math.Sqrt(ux * ux + uy * uy);
        if (slip > 1e-6)
        {
            var slideTime = slip / (3.5 * SlidingFriction * G);
            var t = Math.Min(slideTime, remaining);
            double dx = ux / slip, dy = uy / slip;
            var ovx = vx; var ovy = vy;
            vx -= SlidingFriction * G * dx * t;
            vy -= SlidingFriction * G * dy * t;
            wx -= 2.5 * SlidingFriction * G * dy * t / R;
            wy += 2.5 * SlidingFriction * G * dx * t / R;
            x += (ovx + vx) / 2 * t;
            y += (ovy + vy) / 2 * t;
            remaining -= t;
            moved = true;
            if (t >= slideTime) { wx = -vy / R; wy = vx / R; }   // it grips: from here on it rolls
        }
        if (remaining > 0)
        {
            var speed = Math.Sqrt(vx * vx + vy * vy);
            if (speed > 0)
            {
                var slow = RollingFriction * G;
                if (speed <= StopSpeed || speed <= slow * remaining)
                {
                    x += vx / 2 * remaining; y += vy / 2 * remaining;
                    vx = vy = wx = wy = 0;
                }
                else
                {
                    var after = speed - slow * remaining;
                    var mean = (speed + after) / 2 / speed;
                    x += vx * mean * remaining;
                    y += vy * mean * remaining;
                    vx *= after / speed;
                    vy *= after / speed;
                    wx = -vy / R; wy = vx / R;
                    moved = true;
                }
            }
        }
        return moved || vx != 0 || vy != 0;
    }

    /// <summary>
    /// Two balls meet along the line (nx, ny) from the first to the second. They bounce (a little energy is lost) and rub against each other,
    /// which throws a cut ball slightly off the line and passes sidespin on.
    /// </summary>
    private static void BallBall(int i, int j, double nx, double ny, double closing, double[] vx, double[] vy, double[] wz)
    {
        var jn = (1 + BallRestitution) * closing / 2;
        vx[i] -= jn * nx; vy[i] -= jn * ny;
        vx[j] += jn * nx; vy[j] += jn * ny;

        double tx = -ny, ty = nx;
        var slip = (vx[i] - vx[j]) * tx + (vy[i] - vy[j]) * ty + R * (wz[i] + wz[j]);
        var friction = 0.00995 + 0.108 * Math.Exp(-1.088 * closing / 100);   // Alciatore's fit: stickier at low speed
        var rub = Math.Clamp(-slip / 7, -friction * jn, friction * jn);
        vx[i] += rub * tx; vy[i] += rub * ty;
        vx[j] -= rub * tx; vy[j] -= rub * ty;
        wz[i] += rub / (0.4 * R); wz[j] += rub / (0.4 * R);
    }

    /// <summary>
    /// A ball against a cushion (Han's 2005 model). (nx, ny) points out of the table. The cushion catches the ball a little above its middle, so the ball
    /// is pushed slightly down into the cloth and a spinning ball is kicked sideways along the cushion. Returns how hard it hit (0 if it was moving away).
    /// </summary>
    private static double Cushion(double nx, double ny, ref double vx, ref double vy, ref double wx, ref double wy, ref double wz)
    {
        // into the cushion's own frame: 1 is out through the cushion, 2 along it
        double e2x = -ny, e2y = nx;
        var v1 = vx * nx + vy * ny;
        if (v1 <= 0) return 0;
        var v2 = vx * e2x + vy * e2y;
        var w1 = wx * nx + wy * ny;
        var w2 = wx * e2x + wy * e2y;
        var w3 = wz;

        var s = SinCushionAngle; var c = CosCushionAngle;
        var sx = v1 * s + R * w2;
        var sy = -v2 - R * w3 * c + R * w1 * s;
        var pz = (1 + CushionRestitution) * v1 * c;
        var slip = Math.Sqrt(sx * sx + sy * sy);
        double px, py;
        if (slip / 3.5 <= CushionFriction * pz) { px = sx / 3.5; py = sy / 3.5; }     // it grips the cushion
        else { px = CushionFriction * pz * sx / slip; py = CushionFriction * pz * sy / slip; }   // it slides along it
        var PX = -px * s - pz * c;
        var PY = py;
        var PZ = px * c - pz * s;

        var hit = v1;
        v1 += PX; v2 += PY;
        var k = R / (0.4 * R * R);
        w1 += -k * PY * s;
        w2 += k * (PX * s - PZ * c);
        w3 += k * PY * c;

        vx = v1 * nx + v2 * e2x; vy = v1 * ny + v2 * e2y;
        wx = w1 * nx + w2 * e2x; wy = w1 * ny + w2 * e2y;
        wz = w3;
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
