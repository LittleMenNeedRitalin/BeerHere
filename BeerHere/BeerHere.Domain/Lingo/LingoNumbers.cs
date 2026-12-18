using System.Globalization;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// "Räkneord": a made-up counting system, like the number puzzles of the Linguistics Olympiad. The same date always gives the same system.
/// The base differs from day to day: counting in fours, fives, sixes, sevens, eights, tens or twelves, the easier ones on the lower levels.
/// Level 3 adds a joining word and sometimes puts the units first, level 4 a "minus" for the two digits just below the base,
/// level 5 larger numbers and sometimes puts the multiplier after the base. Levels 6 to 8 count in twenties.
/// </summary>
internal static class LingoNumbers
{
    private sealed record Sys(int Base, bool Conj, bool Minus, bool UnitsFirst, bool MultAfter, int Max);

    /// <summary>The bases a level may use. Small bases first, so the first levels have the fewest words to learn.</summary>
    private static int[] BasesFor(int lv) => lv switch
    {
        1 => [4, 5, 6],
        2 => [5, 6, 7, 8],
        3 => [6, 7, 8, 10],
        4 => [7, 8, 10, 12],
        _ => [8, 10, 12],
    };

    /// <summary>"ett tiotal" and so on: the Swedish word for a group of this many.</summary>
    internal static string GroupNoun(int b) => b switch
    {
        4 => "fyrtal", 5 => "femtal", 6 => "sextal", 7 => "sjutal", 8 => "åttatal", 10 => "tiotal", 12 => "tolvtal",
        _ => throw new ArgumentOutOfRangeException(nameof(b)),
    };

    public static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt) => lv >= 6 ? TryBuildVigesimal(date, lv, salt) : TryBuildDecimal(date, lv, salt);

    /// <summary>
    /// Levels 6 to 8: a system that counts in twenties and fives, like some real languages do. There are words for 1 to 4, 5, 10 and 20.
    /// 17 is "ten five two", 40 is "two twenties". Level 7 says 4, 9, 14 and 19 as "one less than" the next five, and level 8 numbers up to 119 and mixes the order.
    /// </summary>
    private static LingoPuzzle? TryBuildVigesimal(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL);
        var minusRule = lv >= 7;
        var unitsFirst = lv >= 8 && rng.Chance(50);
        var multAfter = lv >= 8 && rng.Chance(50);
        var max = lv switch { 6 => 59, 7 => 99, _ => 119 };

        var consonants = rng.Shuffled("ptkbdgmnslrvhjf");
        var vowels = rng.Shuffled("aeiou").Take(4).ToList();
        var used = new HashSet<string>();
        string Root(int syllables)
        {
            for (var tries = 0; tries < 500; tries++)
            {
                var r = "";
                for (var i = 0; i < syllables; i++) r += consonants[rng.Int(9)].ToString() + vowels[rng.Int(vowels.Count)];
                if (used.Any(u => u[..2] == r[..2])) continue;
                used.Add(r);
                return r;
            }
            throw new InvalidOperationException("Out of roots.");
        }

        var digit = new string[5];
        for (var d = 1; d <= 4; d++) digit[d] = Root(2);
        var five = Root(2); var ten = Root(2); var twenty = Root(2);
        var conj = Root(1);
        var minus = minusRule ? Root(1) : "";

        // 1-19 within one twenty; r is 0 when there is nothing besides the twenties
        List<string>? Small(int r)
        {
            if (r == 0) return [];
            if (minusRule && r % 5 == 4)
            {
                var up = r + 1;                               // 5, 10, 15 or 20
                return up == 20 ? [twenty, minus, digit[1]] : [.. Small(up)!, minus, digit[1]];
            }
            if (r < 5) return [digit[r]];
            if (r == 5) return [five];
            if (r < 10) return [five, digit[r - 5]];
            if (r == 10) return [ten];
            if (r < 15) return [ten, digit[r - 10]];
            if (r == 15) return [ten, five];
            return [ten, five, digit[r - 15]];
        }
        List<string>? Twenties(int q) => q switch
        {
            0 => [],
            1 => [twenty],
            >= 2 and <= 4 => multAfter ? [twenty, digit[q]] : [digit[q], twenty],
            5 => multAfter ? [twenty, five] : [five, twenty],
            _ => null,
        };

        List<string>? Say(int n)
        {
            int q = n / 20, r = n % 20;
            if (minusRule && r == 19 && q > 0) return null;   // 19 is "twenty minus one" and only exists by itself
            var big = Twenties(q);
            if (big is null) return null;
            var small = Small(r)!;
            if (big.Count == 0) return small;
            if (small.Count == 0) return big;
            return unitsFirst ? [.. small, conj, .. big] : [.. big, conj, .. small];
        }

        var pool = Enumerable.Range(1, max).Where(n => Say(n) is not null).ToList();
        string Text(int n) => string.Join(' ', Say(n)!);

        var chosen = new List<int>();
        void Add(int n) { if (!chosen.Contains(n) && pool.Contains(n)) chosen.Add(n); }
        Add(5); Add(10); Add(20);
        Add(rng.Pick(new[] { 2, 3, 6, 7 }));
        Add(rng.Pick(new[] { 11, 12, 13, 16, 17 }));
        Add(40);
        Add(20 + rng.Pick(new[] { 2, 5, 7, 11 }));
        if (minusRule) { Add(rng.Pick(new[] { 4, 9 })); Add(rng.Pick(new[] { 14, 19 })); }
        foreach (var n in rng.Shuffled(pool)) { if (chosen.Count >= 11) break; Add(n); }
        if (chosen.Count < 11) return null;

        var examples = chosen.OrderBy(n => n).Select(n => new LingoExample(Text(n), n.ToString(CultureInfo.InvariantCulture))).ToList();

        var seenWords = chosen.SelectMany(n => Say(n)!).ToHashSet();
        var candidates = rng.Shuffled(pool.Where(n => !chosen.Contains(n) && Say(n)!.All(seenWords.Contains))).ToList();
        var mixed = candidates.Where(n => n > 20 && n % 20 != 0).ToList();
        if (candidates.Count < 5 || mixed.Count < 3) return null;
        var picks = new List<int>(mixed.Take(3));
        picks.AddRange(candidates.Where(n => !picks.Contains(n)).Take(2));
        picks = rng.Shuffled(picks);
        var tasks = new List<LingoTask>();
        for (var i = 0; i < picks.Count; i++)
        {
            var n = picks[i];
            tasks.Add(i % 5 is 0 or 2 or 4
                ? new LingoTask(n.ToString(CultureInfo.InvariantCulture), true, Text(n))
                : new LingoTask(Text(n), false, n.ToString(CultureInfo.InvariantCulture)));
        }

        var (name, place) = LingoGenerator.Identity(date);
        var intro = $"Folket {place} som talar {name} räknar i tjugotal och femtal. Kapitel 2: här är några tal, med orden först och siffrorna under. Hitta systemet. Skriv sedan talen med siffror eller med deras ord.";
        var rules = new List<string>
        {
            $"Det finns ord för 1 till 4, och för 5 («{five}»), 10 («{ten}») och 20 («{twenty}»).",
            "Tal mellan 5 och 19 byggs av femtal, tiotal och ensamma siffror, till exempel 17 som 10 + 5 + 2.",
            multAfter ? $"Flera tjugotal sägs med «{twenty}» först och siffran efter." : $"Flera tjugotal sägs med siffran först, sedan «{twenty}». 40 är två tjugotal.",
            unitsFirst ? "Det som ligger utanför tjugotalen kommer först, sedan tjugotalen." : "Tjugotalen kommer först, sedan resten.",
            $"Mellan delarna står det lilla ordet «{conj}» (som «och»).",
        };
        if (minusRule) rules.Add($"4, 9, 14 och 19 sägs som \"minus ett\" från nästa femtal: «{minus}» betyder minus. 19 finns bara för sig, utan tjugotal framför.");

        var words = new List<LingoWord>();
        for (var d = 1; d <= 4; d++) words.Add(new LingoWord(digit[d], d.ToString(CultureInfo.InvariantCulture)));
        words.Add(new LingoWord(five, "5")); words.Add(new LingoWord(ten, "10")); words.Add(new LingoWord(twenty, "20"));
        words.Add(new LingoWord(conj, "och"));
        if (minusRule) words.Add(new LingoWord(minus, "minus"));

        var free = rng.Pick(new[] { five, ten, twenty });
        var hints = new List<string>
        {
            "Börja med 5, 10 och 20. Ordet för 20 återkommer i alla stora tal.",
            "Titta på talen mellan 5 och 20. Vilka ord återkommer, och i vilken ordning?",
            $"Ett ord gratis: «{free}» betyder {words.First(w => w.Foreign == free).Swedish}.",
        };
        return new LingoPuzzle(date, lv, name, intro, examples, tasks, hints, rules, words, LingoKind.Numbers);
    }

    private static LingoPuzzle? TryBuildDecimal(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL);
        var b = rng.Pick(BasesFor(lv));
        var sys = new Sys(
            Base: b,
            Conj: lv >= 3,
            Minus: lv >= 4,
            UnitsFirst: lv >= 3 && rng.Chance(50),
            MultAfter: lv >= 5 && rng.Chance(50),
            Max: Math.Min(b * b - 1, lv switch { 1 or 2 => 5 * b - 1, 3 or 4 => 6 * b - 1, _ => 10 * b - 1 }));

        // sounds and words
        var consonants = rng.Shuffled("ptkbdgmnslrvhjf");
        var vowels = rng.Shuffled("aeiou").Take(lv <= 2 ? 3 : 4).ToList();
        var used = new HashSet<string>();
        string Root(int syllables)
        {
            for (var tries = 0; tries < 500; tries++)
            {
                var r = "";
                for (var i = 0; i < syllables; i++) r += consonants[rng.Int(9)].ToString() + vowels[rng.Int(vowels.Count)];
                if (used.Any(u => u[..2] == r[..2])) continue;
                used.Add(r);
                return r;
            }
            throw new InvalidOperationException("Out of roots.");
        }

        // With "minus", 8 and 9 are made from 10 - 2 and 10 - 1, so they have no word of their own.
        var lastDigit = sys.Minus ? b - 3 : b - 1;
        var digit = new string[b];
        for (var d = 1; d <= lastDigit; d++) digit[d] = Root(2);
        var baseWord = Root(2);
        var conj = sys.Conj ? Root(1) : "";
        var minus = sys.Minus ? Root(1) : "";

        List<string> Tens(int t) => t == 1 ? [baseWord] : sys.MultAfter ? [baseWord, digit[t]] : [digit[t], baseWord];

        // returns null for numbers this system cannot say
        List<string>? Say(int n)
        {
            int t = n / b, u = n % b;
            if (t == 0) return u <= lastDigit ? [digit[u]] : sys.Minus ? [baseWord, minus, digit[b - u]] : null;
            if (u == 0) return t < b && (t == 1 || digit[t] is not null) ? Tens(t) : null;
            if (sys.Minus && u > lastDigit)
            {
                var up = t + 1;
                if (up >= b || (up != 1 && digit[up] is null)) return null;
                return [.. Tens(up), minus, digit[b - u]];
            }
            if (t >= b || (t != 1 && digit[t] is null) || digit[u] is null) return null;
            var parts = new List<string>();
            if (sys.UnitsFirst) { parts.Add(digit[u]); if (sys.Conj) parts.Add(conj); parts.AddRange(Tens(t)); }
            else { parts.AddRange(Tens(t)); if (sys.Conj) parts.Add(conj); parts.Add(digit[u]); }
            return parts;
        }

        var pool = Enumerable.Range(1, sys.Max).Where(n => Say(n) is not null).ToList();
        string Text(int n) => string.Join(' ', Say(n)!);

        // Examples: the base alone, a plain digit, two round numbers, a few mixed ones, and the minus cases.
        var chosen = new List<int>();
        void Add(int n) { if (!chosen.Contains(n) && pool.Contains(n)) chosen.Add(n); }
        Add(b);
        Add(rng.Pick(pool.Where(n => n < b && n >= 2).ToList()));
        var rounds = rng.Shuffled(pool.Where(n => n % b == 0 && n > b)).ToList();
        foreach (var r in rounds.Take(2)) Add(r);
        Add(b + rng.Pick(pool.Where(n => n < b && n >= 1 && Say(b + n) is not null).ToList()));
        if (sys.Minus)
        {
            foreach (var u in rng.Shuffled(new[] { b - 2, b - 1 })) Add(rng.Pick(pool.Where(n => n % b == u).ToList()));
        }
        var want = Math.Max(lv == 1 ? 9 : 11, lastDigit + 5);
        foreach (var n in rng.Shuffled(pool)) { if (chosen.Count >= want) break; Add(n); }
        if (chosen.Count < want) return null;

        var examples = chosen.OrderBy(n => n).Select(n => new LingoExample(Text(n), n.ToString(CultureInfo.InvariantCulture))).ToList();

        // Tasks: numbers made only of words the examples have shown, never a number that is already there.
        var seenWords = chosen.SelectMany(n => Say(n)!).ToHashSet();
        var candidates = rng.Shuffled(pool.Where(n => !chosen.Contains(n) && Say(n)!.All(seenWords.Contains))).ToList();
        var mixed = candidates.Where(n => n > b && n % b != 0).ToList();
        if (candidates.Count < 5 || mixed.Count < 3) return null;
        var picks = new List<int>(mixed.Take(3));
        picks.AddRange(candidates.Where(n => !picks.Contains(n)).Take(2));
        if (sys.Minus && !picks.Any(n => n % b > lastDigit))
        {
            var m = candidates.FirstOrDefault(n => n % b > lastDigit && !picks.Contains(n));
            if (m != 0) picks[4] = m;
        }
        picks = rng.Shuffled(picks);
        var tasks = new List<LingoTask>();
        for (var i = 0; i < picks.Count; i++)
        {
            var n = picks[i];
            var toForeign = i % 5 is 0 or 2 or 4;     // three one way, two the other
            tasks.Add(toForeign
                ? new LingoTask(n.ToString(CultureInfo.InvariantCulture), true, Text(n))
                : new LingoTask(Text(n), false, n.ToString(CultureInfo.InvariantCulture)));
        }

        var (name, place) = LingoGenerator.Identity(date);
        var intro = $"Folket {place} som talar {name} räknar på sitt eget sätt. Kapitel 2: här är några tal, med orden först och siffrorna under. Hitta systemet. Skriv sedan talen med siffror eller med deras ord.";

        var baseNoun = GroupNoun(b);
        var rules = new List<string>
        {
            $"Talet {b} heter «{baseWord}».",
            $"Ett {baseNoun} sägs med bara «{baseWord}», utan siffra. Flera {baseNoun} sägs med siffran {(sys.MultAfter ? "efter" : "före")} «{baseWord}».",
        };
        if (sys.UnitsFirst) rules.Add($"Ensamma siffror kommer först, sedan {baseNoun}en.");
        else rules.Add($"{char.ToUpper(baseNoun[0], CultureInfo.InvariantCulture)}{baseNoun[1..]}en kommer först, sedan de ensamma siffrorna.");
        if (sys.Conj) rules.Add($"Mellan delarna står det lilla ordet «{conj}» (som «och»).");
        if (sys.Minus) rules.Add($"{b - 2} och {b - 1} sägs som minus: «{minus}» betyder \"minus\". {b - 1} är {b} minus ett, {2 * b - 2} är två {baseNoun} minus två, och så vidare.");

        var words = new List<LingoWord>();
        for (var d = 1; d <= lastDigit; d++) words.Add(new LingoWord(digit[d], d.ToString(CultureInfo.InvariantCulture)));
        words.Add(new LingoWord(baseWord, b.ToString(CultureInfo.InvariantCulture)));
        if (sys.Conj) words.Add(new LingoWord(conj, "och"));
        if (sys.Minus) words.Add(new LingoWord(minus, "minus"));

        var free = seenWords.Where(w => digit.Contains(w)).ToList();
        var clue = free.Count > 0 ? rng.Pick(free) : baseWord;
        var clueMeaning = words.First(w => w.Foreign == clue).Swedish;
        var hints = new List<string>
        {
            "Börja med de allra kortaste talen. Vilket ord står ensamt, och vad betyder det?",
            "Jämför tal som ligger nära varandra eller slutar på samma siffra. Vad är det som är gemensamt, och vad är det som ändras?",
            $"Ett ord gratis: «{clue}» betyder {clueMeaning}.",
        };
        return new LingoPuzzle(date, lv, name, intro, examples, tasks, hints, rules, words, LingoKind.Numbers);
    }
}
