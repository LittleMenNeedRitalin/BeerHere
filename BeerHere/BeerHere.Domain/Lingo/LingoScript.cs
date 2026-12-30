using System.Globalization;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// "Skrift": a made-up writing system where every sign is one syllable. The signs are Braille cells, which every phone can show.
/// Levels 1 to 4 give each syllable its own sign (more syllables each level); at level 5 the sign is built from parts:
/// the left dots say the consonant and the right dots the vowel, and a few syllables are never shown, so they have to be worked out.
/// Level 6 adds a dot for a long vowel (written twice), level 7 a dot for a closing "n", and level 8 writes every word from right to left.
/// </summary>
internal static class LingoScript
{
    private sealed record Syl(string Latin, char Glyph, int C, int V, bool Long = false, bool Coda = false);

    /// <summary>The same syllable with a long vowel (dot 7, bottom left) and/or a closing n (dot 8, bottom right).</summary>
    private static Syl With(Syl s, bool lng, bool coda) =>
        new(s.Latin + (lng ? s.Latin[^1].ToString() : "") + (coda ? "n" : ""), (char)(s.Glyph | (lng ? 0x40 : 0) | (coda ? 0x80 : 0)), s.C, s.V, lng, coda);

    public static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0xD1B54A32D192ED03UL + LingoGenerator.Edition * 0x632BE59BD9B4E019UL + (ulong)salt * 4909UL + (ulong)lv * 70001UL);
        var featural = lv >= 5;
        var longOn = lv >= 6; var codaOn = lv >= 7; var rtl = lv >= 8;
        var consonantCount = lv == 1 ? 3 : lv >= 11 ? 5 : 4;   // the last levels have a bigger alphabet
        var vowelCount = lv <= 2 ? 3 : lv >= 11 ? 5 : 4;
        var cons = rng.Shuffled("ptkmnslbdgvhrj").Take(consonantCount).ToList();
        var vows = rng.Shuffled("aeiou").Take(vowelCount).ToList();

        var syllables = new List<Syl>();
        if (featural)
        {
            var left = rng.Shuffled(Enumerable.Range(1, 7)).Take(consonantCount).ToList();            // dots 1-3
            var right = rng.Shuffled(Enumerable.Range(1, 7)).Take(vowelCount).ToList();               // dots 4-6
            for (var c = 0; c < consonantCount; c++)
                for (var v = 0; v < vowelCount; v++)
                    syllables.Add(new Syl(cons[c].ToString() + vows[v], (char)(0x2800 + left[c] + (right[v] << 3)), c, v));
        }
        else
        {
            var glyphs = rng.Shuffled(Enumerable.Range(1, 63)).ToList();
            var i = 0;
            for (var c = 0; c < consonantCount; c++)
                for (var v = 0; v < vowelCount; v++)
                    syllables.Add(new Syl(cons[c].ToString() + vows[v], (char)(0x2800 + glyphs[i++]), c, v));
            if (lv >= 4)
                for (var v = 0; v < vowelCount; v++)
                    syllables.Add(new Syl(vows[v].ToString(), (char)(0x2800 + glyphs[i++]), -1, v));
        }

        Syl Base(Syl x) => syllables.First(b => b.C == x.C && b.V == x.V);

        // Level 5: keep four syllables out of the examples, but make sure every consonant and every vowel is still seen somewhere.
        var hidden = new List<Syl>();
        if (featural)
        {
            var tries = 0;
            while (tries++ < 200)
            {
                var pick = rng.Shuffled(syllables).Take(lv >= 11 ? 6 : 4).ToList();
                var rest = syllables.Except(pick).ToList();
                if (Enumerable.Range(0, consonantCount).All(c => rest.Count(s => s.C == c) >= 2) && Enumerable.Range(0, vowelCount).All(v => rest.Count(s => s.V == v) >= 2))
                { hidden = pick; break; }
            }
            if (hidden.Count == 0) return null;
        }
        var shown = syllables.Except(hidden).ToList();

        string Latin(IEnumerable<Syl> w) => string.Concat(w.Select(s => s.Latin));
        string Glyphs(IEnumerable<Syl> w)
        {
            var list = w.ToList();
            var g = string.Concat(list.Select(s => s.Glyph));
            var reverse = lv >= 12 ? list.Count >= 3 : rtl;   // level 12: only the long words are written backwards
            return reverse ? new string(g.Reverse().ToArray()) : g;
        }

        // Examples: cover every shown syllable at least once, in words of two or three syllables.
        var words = new List<List<Syl>>();
        var queue = rng.Shuffled(shown);
        while (queue.Count > 0)
        {
            var take = Math.Min(queue.Count, queue.Count == 4 ? 2 : (rng.Chance(40) ? 3 : 2));
            if (queue.Count - take == 1) take = queue.Count;
            words.Add(queue.Take(take).ToList());
            queue.RemoveRange(0, take);
        }
        var target = lv == 1 ? 7 : 9;
        var seenWords = words.Select(Glyphs).ToHashSet();
        var guard = 0;
        while (words.Count < target && guard++ < 100)
        {
            var w = Enumerable.Range(0, rng.Chance(40) ? 3 : 2).Select(_ => rng.Pick(shown)).ToList();
            if (seenWords.Add(Glyphs(w))) words.Add(w);
        }
        if (words.Count is < 6 or > 12) return null;
        if (lv >= 12 && (!words.Any(w => w.Count >= 3) || !words.Any(w => w.Count == 2))) return null;   // both directions must be seen
        if (longOn || codaOn)
        {
            for (var wi = 0; wi < words.Count; wi++)
                words[wi] = words[wi].Select(sy => With(sy, longOn && rng.Chance(25), codaOn && rng.Chance(25))).ToList();
            // every extra dot is shown at least twice, in different words, so the rule can be seen
            for (var k = 0; k < 2; k++)
            {
                if (longOn && words.Sum(w => w.Count(x => x.Long)) < 2) words[k] = words[k].Select((x, i) => i == 0 ? With(Base(x), true, x.Coda) : x).ToList();
                if (codaOn && words.Sum(w => w.Count(x => x.Coda)) < 2) words[k + 2] = words[k + 2].Select((x, i) => i == 0 ? With(Base(x), x.Long, true) : x).ToList();
            }
        }
        words = rng.Shuffled(words);
        var examples = words.Select(w => new LingoExample(Glyphs(w), Latin(w))).ToList();

        // Tasks: three to read aloud, two to pick the right sign. At level 5 every task word contains a syllable that was never shown.
        var exampleGlyphs = examples.Select(e => e.Foreign).ToHashSet();
        var taskWords = new List<List<Syl>>();
        var taskGlyphs = new HashSet<string>();
        for (var tries = 0; tries < 800 && taskWords.Count < 9; tries++)
        {
            var len = rng.Chance(35) ? 3 : 2;
            var w = Enumerable.Range(0, len).Select(_ => rng.Pick(syllables)).ToList();
            if (featural && !w.Any(hidden.Contains)) continue;
            if (!featural && w.Distinct().Count() < w.Count) continue;
            if (longOn || codaOn)
            {
                w = w.Select(sy => With(sy, longOn && rng.Chance(35), codaOn && rng.Chance(30))).ToList();
                if (!w.Any(x => x.Long || x.Coda)) continue;
            }
            var g = Glyphs(w);
            if (exampleGlyphs.Contains(g) || !taskGlyphs.Add(g)) continue;
            taskWords.Add(w);
        }
        if (taskWords.Count < 9) return null;

        var tasks = new List<LingoTask>();
        for (var i = 0; i < 5; i++)
        {
            var w = taskWords[i];
            if (i == 2 && lv >= 2)
            {
                // gap: the signs are shown together with the word in letters, one syllable of it missing; give the missing syllable
                var hole = rng.Int(w.Count);
                var spelled = string.Concat(w.Select((x, k) => k == hole ? "_" : x.Latin));
                tasks.Add(new LingoTask(Glyphs(w) + "   =   " + spelled, false, w[hole].Latin));
                continue;
            }
            if (i < 3) { tasks.Add(new LingoTask(Glyphs(w), false, Latin(w))); continue; }
            // choices differ from the right one in a single syllable that shares its consonant or its vowel
            var choices = new List<string> { Glyphs(w) };
            for (var tries = 0; tries < 100 && choices.Count < 4; tries++)
            {
                var pos = rng.Int(w.Count);
                var orig = w[pos];
                var b0 = Base(orig);
                var near = syllables.Where(s => s != b0 && (s.C == orig.C || s.V == orig.V)).Select(s => With(s, orig.Long, orig.Coda)).ToList();
                if (longOn) near.Add(With(b0, !orig.Long, orig.Coda));
                if (codaOn) near.Add(With(b0, orig.Long, !orig.Coda));
                if (near.Count == 0) continue;
                var copy = w.ToList(); copy[pos] = rng.Pick(near);
                var g = Glyphs(copy);
                if (!choices.Contains(g) && !exampleGlyphs.Contains(g)) choices.Add(g);
            }
            if (choices.Count < 4) return null;
            tasks.Add(new LingoTask(Latin(w), true, Glyphs(w), rng.Shuffled(choices)));
        }

        // a match: four more words, the signs of each to be paired with how it is read
        tasks.Add(LingoGenerator.MatchTask(rng, taskWords.Skip(5).Take(4).Select(w => (Glyphs(w), Latin(w))).ToList()));

        var (name, place) = LingoGenerator.Identity(date);
        var intro = LingoGenerator.Intro(date, 3, name, place);

        var rules = new List<string> { rtl ? "Varje tecken står för en stavelse." : "Varje tecken står för en stavelse. Orden läses från vänster till höger." };
        if (featural)
        {
            rules.Add("Tecknen är byggda av delar: punkterna till vänster visar konsonanten och punkterna till höger vokalen.");
            rules.Add($"{(hidden.Count == 6 ? "Sex" : "Fyra")} stavelser fanns inte med bland exemplen, men går att räkna ut när man vet delarna.");
        }
        else if (lv >= 4) rules.Add("Vokalerna har också egna tecken när de står ensamma.");
        if (longOn) rules.Add("Pricken nere till vänster betyder lång vokal: vokalen sägs två gånger.");
        if (codaOn) rules.Add("Pricken nere till höger betyder att stavelsen slutar på n.");
        if (lv >= 12) rules.Add("Ord med tre tecken skrivs från höger till vänster, ord med två tecken från vänster till höger.");
        else if (rtl) rules.Add("Orden skrivs från höger till vänster.");

        var sylList = syllables.OrderBy(s => s.C).ThenBy(s => s.V).Select(s => new LingoWord(s.Glyph.ToString(), s.Latin)).ToList();
        var clue = rng.Pick(shown);
        var hints = new List<string>
        {
            "Hitta ett tecken som återkommer i flera ord. Vilket ljud har orden gemensamt, och i vilken ordning?",
            featural
                ? "Titta på prickarna i varje tecken. Vad har tecknen för ta och te gemensamt? Vänster sida och höger sida kan betyda olika saker."
                : "Börja med de kortaste orden. Om ett ord bara har två tecken vet du vilka ljud som ska fördelas på dem.",
            $"Ett tecken gratis: «{clue.Glyph}» läses «{clue.Latin}».",
        };
        return new LingoPuzzle(date, lv, name, intro, examples, tasks, hints, rules, sylList, LingoKind.Script);
    }
}
