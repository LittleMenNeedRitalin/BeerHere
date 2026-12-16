using System.Globalization;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// "Räkneord": a made-up counting system, like the number puzzles of the Linguistics Olympiad. The same date always gives the same system.
/// Level 1 counts in fives; from level 2 in tens. Level 3 adds a joining word and sometimes puts the units first, level 4 a "minus" for 8 and 9,
/// level 5 numbers up to 99 and sometimes puts the multiplier after the base.
/// </summary>
internal static class LingoNumbers
{
    private sealed record Sys(int Base, bool Conj, bool Minus, bool UnitsFirst, bool MultAfter, int Max);

    public static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xA24BAED4963EE407UL + (ulong)salt * 6151UL + (ulong)lv * 92821UL);
        var sys = new Sys(
            Base: lv == 1 ? 5 : 10,
            Conj: lv >= 3,
            Minus: lv >= 4,
            UnitsFirst: lv >= 3 && rng.Chance(50),
            MultAfter: lv >= 5 && rng.Chance(50),
            Max: lv switch { 1 => 24, 2 => 49, 3 => 59, 4 => 59, _ => 99 });
        var b = sys.Base;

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
        var want = lv == 1 ? 9 : 11;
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
        var intro = $"Kapitel 2: folket {place} som talar {name} räknar på sitt eget sätt. Här är några tal, skrivna med siffror och med deras egna ord. "
            + "Hitta mönstret och fyll i resten.";

        var baseNoun = b == 5 ? "femtal" : "tiotal";
        var rules = new List<string>
        {
            $"Talet {b} heter «{baseWord}».",
            $"Ett {baseNoun} sägs med bara «{baseWord}», utan siffra. Flera {baseNoun} sägs med siffran {(sys.MultAfter ? "efter" : "före")} «{baseWord}».",
        };
        if (sys.UnitsFirst) rules.Add("Ensamma siffror kommer först, sedan tiotalen.");
        else rules.Add("Tiotalen kommer först, sedan de ensamma siffrorna.");
        if (sys.Conj) rules.Add($"Mellan delarna står det lilla ordet «{conj}» (som «och»).");
        if (sys.Minus) rules.Add($"8 och 9 sägs som minus: «{minus}» betyder \"minus\". 9 är tio minus ett, 18 är två tiotal minus två, och så vidare.");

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
