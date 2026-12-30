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

    public static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt) =>
        lv >= 8 && IsMathDay(date) ? TryBuildMath(date, lv, salt) : lv >= 6 ? TryBuildVigesimal(date, lv, salt) : TryBuildDecimal(date, lv, salt);

    /// <summary>
    /// Levels 6 to 8: a system that counts in twenties and fives, like some real languages do. There are words for 1 to 4, 5, 10 and 20.
    /// 17 is "ten five two", 40 is "two twenties". Level 7 says 4, 9, 14 and 19 as "one less than" the next five, and level 8 numbers up to 119 and mixes the order.
    /// </summary>
    private static LingoPuzzle? TryBuildVigesimal(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + LingoGenerator.Edition * 0x632BE59BD9B4E019UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL);
        var minusRule = lv >= 7;
        var unitsFirst = lv >= 8 && rng.Chance(50);
        var multAfter = lv >= 8 && rng.Chance(50);
        var max = lv switch { 6 => 59, 7 => 99, <= 10 => 119, 11 => 199, _ => 399 };   // levels 11 and 12 count far beyond the first hundred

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
        // 6 to 19 by adding five, ten and the digits (no "minus"): 7 is five two, 17 is ten five two
        List<string> Plain(int n) => n < 10 ? [five, digit[n - 5]] : n == 10 ? [ten] : n < 15 ? [ten, digit[n - 10]] : n == 15 ? [ten, five] : [ten, five, digit[n - 15]];
        List<string>? Twenties(int q) => q switch
        {
            0 => [],
            1 => [twenty],
            >= 2 and <= 4 => multAfter ? [twenty, digit[q]] : [digit[q], twenty],
            5 => multAfter ? [twenty, five] : [five, twenty],
            >= 6 when lv >= 11 => multAfter ? [twenty, .. Plain(q)] : [.. Plain(q), twenty],   // the number of twenties is said like any small number, by adding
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
        if (lv >= 11) { Add(100); Add(rng.Pick(new[] { 120, 140, 160 })); }
        if (lv >= 12) Add(rng.Pick(new[] { 200, 260, 300 }));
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

        // a match: three or four more numbers, the words of each to be paired with the figures
        var matchNumbers = candidates.Where(n => !picks.Contains(n)).Take(4).ToList();
        if (matchNumbers.Count >= 3) tasks.Add(LingoGenerator.MatchTask(rng, matchNumbers.Select(n => (Text(n), n.ToString(CultureInfo.InvariantCulture))).ToList()));

        var (name, place) = LingoGenerator.Identity(date);
        var intro = LingoGenerator.Intro(date, 2, name, place);
        var rules = new List<string>
        {
            $"Det finns ord för 1 till 4, och för 5 («{five}»), 10 («{ten}») och 20 («{twenty}»).",
            "Tal mellan 5 och 19 byggs av femtal, tiotal och ensamma siffror, till exempel 17 som 10 + 5 + 2.",
            multAfter ? $"Flera tjugotal sägs med «{twenty}» först och siffran efter." : $"Flera tjugotal sägs med siffran först, sedan «{twenty}». 40 är två tjugotal.",
            unitsFirst ? "Det som ligger utanför tjugotalen kommer först, sedan tjugotalen." : "Tjugotalen kommer först, sedan resten.",
            $"Mellan delarna står det lilla ordet «{conj}» (som «och»).",
        };
        if (lv >= 11) rules.Add("Fler än fem tjugotal: antalet tjugotal sägs som ett vanligt litet tal (7 är femtal + 2), tillsammans med tjugotalsordet.");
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
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + LingoGenerator.Edition * 0x632BE59BD9B4E019UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL);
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

        // a match: three or four more numbers, the words of each to be paired with the figures
        var matchNumbers = candidates.Where(n => !picks.Contains(n)).Take(4).ToList();
        if (matchNumbers.Count >= 3) tasks.Add(LingoGenerator.MatchTask(rng, matchNumbers.Select(n => (Text(n), n.ToString(CultureInfo.InvariantCulture))).ToList()));

        var (name, place) = LingoGenerator.Identity(date);
        var intro = LingoGenerator.Intro(date, 2, name, place);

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

    /// <summary>The hard number chapter has a second form on every other day: sums written in the language itself, with no Swedish at all.</summary>
    internal static bool IsMathDay(DateOnly date) => (date.DayNumber + (int)LingoGenerator.Edition) % 2 == 0;

    /// <summary>
    /// "Räknestund" (level 8): only sums such as "A • B = C", written entirely in the made-up language. There is no Swedish and no digits, so the meaning of every
    /// word has to be worked out from the sums alone. The examples are picked until exactly one reading of the words fits all of them.
    /// </summary>
    private static LingoPuzzle? TryBuildMath(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + LingoGenerator.Edition * 0x632BE59BD9B4E019UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL + 0x51ED27UL);
        var b = rng.Pick(new[] { 6, 7, 8 });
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

        // word[v] says the number v for 1 <= v < b, and baseWord says b itself
        var word = new string[b];
        for (var v = 1; v < b; v++) word[v] = Root(2);
        var baseWord = Root(2);
        var conj = Root(1);
        var limit = b * b;   // numbers below this can be said

        List<string> Say(int n)
        {
            int t = n / b, u = n % b;
            if (t == 0) return [word[u]];
            var parts = new List<string>();
            if (t == 1) parts.Add(baseWord); else { parts.Add(word[t]); parts.Add(baseWord); }
            if (u > 0) { parts.Add(conj); parts.Add(word[u]); }
            return parts;
        }
        string Text(int n) => string.Join(' ', Say(n));

        // all the ways to read the words: value[i] is the number word i stands for (words 0..b-2 are the digits, word b-1 the base)
        var wordIndex = new Dictionary<string, int>();
        for (var v = 1; v < b; v++) wordIndex[word[v]] = v - 1;
        wordIndex[baseWord] = b - 1;
        var readings = new List<int[]>();
        void Permute(int[] a, int k)
        {
            if (k == a.Length) { readings.Add((int[])a.Clone()); return; }
            for (var i = k; i < a.Length; i++) { (a[k], a[i]) = (a[i], a[k]); Permute(a, k + 1); (a[k], a[i]) = (a[i], a[k]); }
        }
        Permute(Enumerable.Range(1, b).ToArray(), 0);

        // which words make up each number, as indexes: the first (or only) part, the second part when the first is a multiplier, and the part after the joining word
        var first = new int[limit]; var second = new int[limit]; var tail = new int[limit];
        for (var n = 1; n < limit; n++)
        {
            var s = Say(n);
            var cj = s.IndexOf(conj);
            var head = cj < 0 ? s : s.Take(cj).ToList();
            first[n] = wordIndex[head[0]]; second[n] = head.Count > 1 ? wordIndex[head[1]] : -1; tail[n] = cj < 0 ? -1 : wordIndex[s[cj + 1]];
        }
        int Read(int[] value, int n) => (second[n] < 0 ? value[first[n]] : value[first[n]] * value[second[n]]) + (tail[n] < 0 ? 0 : value[tail[n]]);
        bool Fits(int[] v, (int A, char Op, int B, int C) q) => (q.Op == '+' ? Read(v, q.A) + Read(v, q.B) : Read(v, q.A) * Read(v, q.B)) == Read(v, q.C);

        var sums = new List<(int A, char Op, int B, int C)>();
        for (var x = 1; x < limit; x++)
            for (var y = x; y < limit; y++)
            {
                if (x + y < limit) sums.Add((x, '+', y, x + y));
                if (x >= 2 && y >= 2 && x <= b && y <= b + 1 && x * y < limit) sums.Add((x, '•', y, x * y));
            }
        // small sums first (with some shuffling), so the first rows are easy to read
        var order = sums.Select(q => (q, key: q.A + q.B + q.C + rng.Int(14))).OrderBy(t => t.key).Select(t => t.q).ToList();

        // every word has to turn up, so each sum is taken only if it shows a word that has not been seen yet; a few easy ones are added to that
        var chosen = new List<(int A, char Op, int B, int C)>();
        var seenWords = new HashSet<string>();
        var allWords = word.Skip(1).Append(baseWord).Append(conj).ToHashSet();
        foreach (var q in order)
        {
            if (seenWords.IsSupersetOf(allWords)) break;
            var parts = new[] { q.A, q.B, q.C }.SelectMany(Say).ToList();
            if (parts.Any(p => !seenWords.Contains(p))) { chosen.Add(q); foreach (var p in parts) seenWords.Add(p); }
        }
        foreach (var q in order) { if (chosen.Count >= 11) break; if (!chosen.Contains(q)) chosen.Add(q); }
        chosen = chosen.OrderBy(q => q.A + q.B + q.C).ToList();
        var alive = readings.Where(v => chosen.All(q => Fits(v, q))).ToList();
        if (alive.Count != 1 || chosen.Count < 8) return null;

        string Eq(int a, char op, int c, int r) => $"{Text(a)} {op} {Text(c)} = {Text(r)}";
        var examples = chosen.Select(s => new LingoExample(Eq(s.A, s.Op, s.B, s.C), "")).ToList();

        // tasks: sums not shown yet, made only of words the examples have used
        var seen = chosen.SelectMany(s => new[] { s.A, s.B, s.C }).SelectMany(Say).ToHashSet();
        var shown = chosen.Select(s => (s.A, s.Op, s.B)).ToHashSet();
        var fresh = order.Where(s => !shown.Contains((s.A, s.Op, s.B)) && !shown.Contains((s.B, s.Op, s.A))
                                     && new[] { s.A, s.B, s.C }.SelectMany(Say).All(seen.Contains) && s.C >= b).ToList();
        if (fresh.Count < 5) return null;
        var tasks = new List<LingoTask>();
        for (var i = 0; i < 5; i++)
        {
            var s = fresh[i];
            tasks.Add(i % 5 is 1 or 3
                ? new LingoTask($"{Text(s.A)} {s.Op} ? = {Text(s.C)}", true, Text(s.B))
                : new LingoTask($"{Text(s.A)} {s.Op} {Text(s.B)} = ?", true, Text(s.C)));
        }
        var (name, place) = LingoGenerator.Identity(date);
        var noun = GroupNoun(b);
        var intro = $"Så räknar {name}, språket {place}. Kapitel 2: här finns inga svenska ord, bara räknestycken på språket självt. Ta reda på vad orden betyder genom att räkna.";
        var rules = new List<string>
        {
            "Räknestycken skrivs med • (gånger), + (plus) och = (är lika med). Allt annat är språkets egna ord.",
            $"Det finns ett eget ord för varje tal upp till {b - 1}, och ett för grundtalet «{baseWord}».",
            $"Ett {noun} sägs med bara «{baseWord}». Flera {noun} sägs med siffran före «{baseWord}».",
            $"Efter {noun}en står det lilla ordet «{conj}», sedan den ensamma siffran. Det ordet är inget tal.",
        };

        var words = new List<LingoWord>();
        for (var v = 1; v < b; v++) words.Add(new LingoWord(word[v], v.ToString(CultureInfo.InvariantCulture)));
        words.Add(new LingoWord(baseWord, b.ToString(CultureInfo.InvariantCulture)));
        words.Add(new LingoWord(conj, "och"));

        var free = rng.Pick(seen.Where(w => w != conj).ToList());
        var freeValue = words.First(w => w.Foreign == free).Swedish;
        var hints = new List<string>
        {
            "Börja med räknestycken där en av delarna är ett ensamt ord. Ett tal gånger sig självt eller plus sig självt säger mest.",
            "Det finns bara en möjlig betydelse för varje ord, och den går att räkna sig fram till. Pröva och se om stycket stämmer.",
            $"Ett ord gratis: «{free}» är talet {freeValue}.",
        };
        return new LingoPuzzle(date, lv, name, intro, examples, tasks, hints, rules, words, LingoKind.Numbers, IsMath: true);
    }
}
