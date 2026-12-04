namespace BeerHere.Domain.Pool;

public enum PoolGroup { None, Solids, Stripes }

/// <summary>Eight-ball: solids against stripes, finish with the eight. Nine-ball: always hit the lowest ball first, win with the nine.</summary>
public enum PoolVariant { EightBall, NineBall }

public enum ShotVerdict { Continue, ShooterWins, ShooterLoses }

/// <summary>What the rules say about one shot.</summary>
public sealed record ShotJudgement(
    bool Foul,
    string? FoulText,
    ShotVerdict Verdict,
    PoolGroup AssignedGroup,
    bool KeepsTurn,
    bool Rerack,
    bool RespotNine = false);

/// <summary>
/// Eight-ball: one player pots the solids (1-7) and the other the stripes (9-15), and whoever pots all of their balls and then
/// the eight wins. The rules here are the usual bar-table ones, kept simple: no calling of pockets.
/// </summary>
public static class PoolRules
{
    public const int EightBall = 8;

    public static PoolGroup GroupOf(int ball) => ball switch
    {
        >= 1 and <= 7 => PoolGroup.Solids,
        >= 9 and <= 15 => PoolGroup.Stripes,
        _ => PoolGroup.None,
    };

    public static PoolGroup Opposite(PoolGroup group) => group switch
    {
        PoolGroup.Solids => PoolGroup.Stripes,
        PoolGroup.Stripes => PoolGroup.Solids,
        _ => PoolGroup.None,
    };

    public static IEnumerable<int> BallsOf(PoolGroup group) => group switch
    {
        PoolGroup.Solids => Enumerable.Range(1, 7),
        PoolGroup.Stripes => Enumerable.Range(9, 7),
        _ => [],
    };

    /// <summary>
    /// Judges a shot. <paramref name="before"/> is how the balls stood before it, <paramref name="shooterGroup"/> the group of the
    /// player who took it (None while the table is still open) and <paramref name="tableBroken"/> whether the opening shot is done.
    /// </summary>
    public static ShotJudgement Judge(PoolVariant variant, PoolBalls before, PoolGroup shooterGroup, bool tableBroken, ShotSimulation shot, int? calledPocket = null) =>
        variant == PoolVariant.NineBall ? JudgeNineBall(before, shot) : JudgeEightBall(before, shooterGroup, tableBroken, shot, calledPocket);

    /// <summary>In eight-ball the player who is on the eight must say which pocket it goes in. A player is on the eight when the table is taken and their group is gone.</summary>
    public static bool MustCallPocket(PoolVariant variant, PoolBalls balls, PoolGroup group, bool tableBroken) =>
        variant == PoolVariant.EightBall && tableBroken && group != PoolGroup.None && balls.AllPotted(BallsOf(group)) && !balls.Potted[EightBall];

    public static ShotJudgement JudgeEightBall(PoolBalls before, PoolGroup shooterGroup, bool tableBroken, ShotSimulation shot, int? calledPocket = null)
    {
        var open = shooterGroup == PoolGroup.None;
        var onTheEight = !open && before.AllPotted(BallsOf(shooterGroup));
        var scratched = shot.Potted.Contains(0);
        var eightPotted = shot.Potted.Contains(EightBall);

        // fouls
        string? foul = null;
        if (scratched) foul = "Vita bollen föll i hål";
        else if (shot.FirstContact is not { } first) foul = "Vita bollen träffade ingen boll";
        else if (open && first == EightBall) foul = "Åttan träffades först";
        else if (onTheEight && first != EightBall) foul = "Åttan skulle träffas först";
        else if (!open && !onTheEight && GroupOf(first) != shooterGroup) foul = "Fel boll träffades först";
        else if (!shot.ReachedCushionAfterContact) foul = "Ingen boll nådde kanten";

        // the eight in a pocket ends the game (or, on the opening shot, the balls are set up again)
        if (eightPotted)
        {
            if (!tableBroken)
                return new ShotJudgement(false, null, ShotVerdict.Continue, PoolGroup.None, KeepsTurn: true, Rerack: true);
            if (onTheEight && foul is null && calledPocket is { } called && shot.PocketOf(EightBall) != called)
                return new ShotJudgement(true, "Åttan lades i fel hål", ShotVerdict.ShooterLoses, PoolGroup.None, false, false);
            var wins = onTheEight && foul is null;
            return new ShotJudgement(foul is not null, foul, wins ? ShotVerdict.ShooterWins : ShotVerdict.ShooterLoses,
                PoolGroup.None, false, false);
        }

        if (foul is not null)
            return new ShotJudgement(true, foul, ShotVerdict.Continue, PoolGroup.None, false, false);

        // a clean shot: the table may be decided by the first ball that falls
        var objectBalls = shot.Potted.Where(b => b != 0 && b != EightBall).ToList();
        var assigned = PoolGroup.None;
        var group = shooterGroup;
        if (open && tableBroken && objectBalls.Count > 0)
        {
            assigned = GroupOf(objectBalls[0]);
            group = assigned;
        }

        // the shooter keeps playing after potting one of their own (anything at all on the opening shot)
        var keeps = group == PoolGroup.None
            ? !tableBroken && objectBalls.Count > 0
            : objectBalls.Any(b => GroupOf(b) == group);
        return new ShotJudgement(false, null, ShotVerdict.Continue, assigned, keeps, false);
    }

    /// <summary>
    /// Nine-ball: the cue ball must hit the lowest numbered ball first, any ball that falls lets you keep shooting, and potting the nine
    /// (legally) wins. The nine that falls on a foul is put back on the table.
    /// </summary>
    public static ShotJudgement JudgeNineBall(PoolBalls before, ShotSimulation shot)
    {
        var lowest = Enumerable.Range(1, 9).First(b => !before.Potted[b]);
        string? foul = null;
        if (shot.Potted.Contains(0)) foul = "Vita bollen föll i hål";
        else if (shot.FirstContact is not { } first) foul = "Vita bollen träffade ingen boll";
        else if (first != lowest) foul = $"Lägsta bollen ({lowest}) skulle träffas först";
        else if (!shot.ReachedCushionAfterContact) foul = "Ingen boll nådde kanten";

        var ninePotted = shot.Potted.Contains(9);
        if (foul is not null)
            return new ShotJudgement(true, foul, ShotVerdict.Continue, PoolGroup.None, false, false, RespotNine: ninePotted);
        if (ninePotted)
            return new ShotJudgement(false, null, ShotVerdict.ShooterWins, PoolGroup.None, false, false);
        return new ShotJudgement(false, null, ShotVerdict.Continue, PoolGroup.None, shot.Potted.Any(b => b != 0), false);
    }
}
