using System.Globalization;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// Makes the day's puzzle. The same date always gives the same puzzle (so every friend gets the same one), and every date gives a different language:
/// its sounds, words and grammar are drawn from the date. The difficulty follows the weekday: Monday is gentle, Sunday has the most rules.
/// <list type="bullet">
/// <item>Level 1: word order, plural.</item>
/// <item>Level 2: + past tense.</item>
/// <item>Level 3: + a mark on the object.</item>
/// <item>Level 4: + adjectives (before or after the noun).</item>
/// <item>Level 5: + adjectives that agree in plural, and a verb that agrees with a plural subject.</item>
/// <item>Level 6: + negation.</item>
/// <item>Level 7: + two sorts of nouns with different plural endings (which sort a word is can only be seen in the examples).</item>
/// <item>Level 8: + one irregular plural and one irregular past tense.</item>
/// </list>
/// Each language gets its own four "grammar" consonants that never occur inside ordinary words, so where an ending starts is always possible to see.
/// </summary>
public static class LingoGenerator
{
    public const int Levels = 8;

    public static int LevelFor(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => 1,
        DayOfWeek.Tuesday => 2,
        DayOfWeek.Wednesday => 2,
        DayOfWeek.Thursday => 3,
        DayOfWeek.Friday => 3,
        DayOfWeek.Saturday => 4,
        _ => 5,
    };

    /// <summary>The puzzle for a date. Pass <paramref name="level"/> to practise at another difficulty than the weekday's.</summary>
    public static LingoPuzzle For(DateOnly date, int? level = null, LingoKind kind = LingoKind.Sentences)
    {
        var lv = Math.Clamp(level ?? LevelFor(date.DayOfWeek), 1, Levels);
        for (var salt = 0; salt < 80; salt++)
        {
            var puzzle = kind switch
            {
                LingoKind.Numbers => LingoNumbers.TryBuild(date, lv, salt),
                LingoKind.Script => LingoScript.TryBuild(date, lv, salt),
                _ => TryBuild(date, lv, salt),
            };
            if (puzzle is not null) return puzzle;
        }
        throw new InvalidOperationException($"Could not build a lingo puzzle for {date:yyyy-MM-dd} level {lv} ({kind}).");
    }

    // ----- the Swedish side -----

    private sealed record Word(string Sg, string Pl);
    private sealed record VerbSv(string Pres, string Past);

    private static readonly Word[] NounsSv =
    [
        new("katt", "katter"), new("hund", "hundar"), new("fisk", "fiskar"), new("fågel", "fåglar"), new("bok", "böcker"),
        new("boll", "bollar"), new("häst", "hästar"), new("kråka", "kråkor"), new("groda", "grodor"), new("björn", "björnar"),
        new("räv", "rävar"), new("mus", "möss"), new("ko", "kor"), new("get", "getter"),
    ];

    private static readonly VerbSv[] VerbsSv =
    [
        new("ser", "såg"), new("jagar", "jagade"), new("hör", "hörde"), new("tar", "tog"), new("hittar", "hittade"), new("äter", "åt"), new("följer", "följde"),
    ];

    private static readonly Word[] AdjectivesSv =
    [
        new("stor", "stora"), new("liten", "små"), new("röd", "röda"), new("snabb", "snabba"), new("gammal", "gamla"), new("glad", "glada"), new("svart", "svarta"),
    ];

    private static readonly string[] Places =
    [
        "vid en lugn flodmynning", "uppe på ett blåsigt berg", "på en liten ö", "i en dal full av äppelträd", "bakom en mycket lång mur", "mitt i en stor skog",
    ];

    // ----- the made-up language -----

    private enum Order { SubjectObjectVerb, SubjectVerbObject, VerbSubjectObject }
    private enum Place { Suffix, Prefix, Reduplication, Particle }
    private enum NegMode { BeforeVerb, AfterVerb, Suffix }

    internal sealed class Rng(ulong seed)
    {
        private ulong state = seed;

        public ulong Next()
        {
            state += 0x9E3779B97F4A7C15UL;
            var z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int Int(int n) => (int)(Next() % (ulong)n);
        public bool Chance(int percent) => Int(100) < percent;
        public T Pick<T>(IReadOnlyList<T> items) => items[Int(items.Count)];

        public List<T> Shuffled<T>(IEnumerable<T> items)
        {
            var list = items.ToList();
            for (var i = list.Count - 1; i > 0; i--) { var j = Int(i + 1); (list[i], list[j]) = (list[j], list[i]); }
            return list;
        }
    }

    private sealed class Grammar
    {
        public int Level;
        public Order Order;
        public Place PluralPlace;      // Suffix, Prefix or Reduplication
        public Place PastPlace;        // Suffix, Prefix or Particle
        public bool Past, ObjectMark, Adjectives, AdjectiveBefore, AdjectiveAgrees, VerbAgrees, Negation, Classes;
        public string PluralAffix = "", PastAffix = "", ObjectAffix = "", AgreeAffix = "", NegAffix = "", PluralAffixB = "";
        public NegMode NegMode;

        /// <summary><paramref name="cls"/> 1 is the second sort of noun, which has its own plural ending.</summary>
        public string Plural(string root, bool plural, int cls = 0)
        {
            if (!plural) return root;
            var affix = cls == 1 ? PluralAffixB : PluralAffix;
            return PluralPlace switch
            {
                Place.Prefix => affix + root,
                Place.Reduplication => root[..2] + root,
                _ => root + affix,
            };
        }

        /// <summary>A noun phrase from an already inflected noun (the day's grammar decides the plural, so the caller does it).</summary>
        public string Np(string noun, bool plural, string? adjRoot, bool isObject)
        {
            if (isObject && ObjectMark) noun += ObjectAffix;
            if (adjRoot is null) return noun;
            var adj = AdjectiveAgrees ? Plural(adjRoot, plural) : adjRoot;
            return AdjectiveBefore ? adj + " " + noun : noun + " " + adj;
        }

        public string Verb(string root, bool subjectPlural, bool past, bool negated = false, string? irregularPast = null)
        {
            var form = past && irregularPast is not null ? irregularPast : root;
            if (VerbAgrees && subjectPlural) form += AgreeAffix;
            if (past && irregularPast is null)
                form = PastPlace switch
                {
                    Place.Prefix => PastAffix + form,
                    Place.Particle => PastAffix + " " + form,
                    _ => form + PastAffix,
                };
            if (!negated) return form;
            return NegMode switch
            {
                NegMode.BeforeVerb => NegAffix + " " + form,
                NegMode.AfterVerb => form + " " + NegAffix,
                _ => form + NegAffix,
            };
        }

        public string Sentence(string subject, string verb, string obj) => Order switch
        {
            Order.SubjectObjectVerb => $"{subject} {obj} {verb}",
            Order.SubjectVerbObject => $"{subject} {verb} {obj}",
            _ => $"{verb} {subject} {obj}",
        };
    }

    /// <summary>One sentence, described by which words it uses. Roots are the made-up words, indexes point into the day's chosen vocabulary.</summary>
    private sealed record Spec(int Subject, bool SubjectPlural, int Verb, bool Past, int Object, bool ObjectPlural, int SubjectAdj = -1, int ObjectAdj = -1, bool Neg = false);

    private static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt)
    {
        var rng = new Rng((ulong)(date.DayNumber + 1) * 0x9E3779B1UL + (ulong)salt * 7919UL + (ulong)lv * 104729UL);

        // Sounds: four consonants kept for endings, seven for words, and a few vowels.
        var consonants = rng.Shuffled("ptkbdgmnslrvhjf");
        var vowels = rng.Shuffled("aeiou").Take(lv <= 2 ? 3 : 4).ToList();
        var reservedCount = lv >= 6 ? 6 : 4;
        var reserved = consonants.Take(reservedCount).ToList();
        var wordConsonants = consonants.Skip(reservedCount).Take(7).ToList();

        string Affix(int n) => reserved[n].ToString() + rng.Pick(vowels);

        var g = new Grammar
        {
            Level = lv,
            Order = rng.Pick(new[] { Order.SubjectObjectVerb, Order.SubjectVerbObject, Order.VerbSubjectObject }),
            PluralPlace = rng.Pick(new[] { Place.Suffix, Place.Prefix, Place.Reduplication }),
            PastPlace = rng.Pick(new[] { Place.Suffix, Place.Prefix, Place.Particle }),
            Past = lv >= 2,
            ObjectMark = lv >= 3,
            Adjectives = lv >= 4,
            AdjectiveBefore = rng.Chance(50),
            AdjectiveAgrees = lv >= 5,
            VerbAgrees = lv >= 5,
            PluralAffix = Affix(0),
            PastAffix = Affix(1),
            ObjectAffix = Affix(2),
            AgreeAffix = Affix(3),
        };
        if (lv >= 6)
        {
            g.Negation = true;
            g.NegAffix = Affix(4);
            g.NegMode = rng.Pick(new[] { NegMode.BeforeVerb, NegMode.AfterVerb, NegMode.Suffix });
        }
        if (lv >= 7)
        {
            g.Classes = true;
            g.PluralAffixB = Affix(5);
            if (g.PluralPlace == Place.Reduplication) g.PluralPlace = Place.Suffix;   // two endings need something to be an ending
        }

        // Words: seven nouns, three verbs and (from level 4) three adjectives, each with its own two-syllable root.
        var usedRoots = new HashSet<string>();
        string NewRoot()
        {
            for (var tries = 0; tries < 500; tries++)
            {
                var root = $"{rng.Pick(wordConsonants)}{rng.Pick(vowels)}{rng.Pick(wordConsonants)}{rng.Pick(vowels)}";
                if (usedRoots.Any(r => r[..2] == root[..2] || r == root)) continue;
                usedRoots.Add(root);
                return root;
            }
            throw new InvalidOperationException("Out of roots.");
        }

        var nouns = rng.Shuffled(NounsSv).Take(7).ToList();
        var nounRoots = nouns.Select(_ => NewRoot()).ToList();
        var verbs = rng.Shuffled(VerbsSv).Take(3).ToList();
        var verbRoots = verbs.Select(_ => NewRoot()).ToList();
        var adjectives = g.Adjectives ? rng.Shuffled(AdjectivesSv).Take(3).ToList() : [];
        var adjectiveRoots = adjectives.Select(_ => NewRoot()).ToList();

        var nounClass = nouns.Select(_ => g.Classes ? rng.Int(2) : 0).ToArray();
        var irrNoun = -1; string irrPluralRoot = "";
        var irrVerb = -1; string irrPastRoot = "";

        string NounForm(int idx, bool plural) =>
            !plural ? nounRoots[idx] : idx == irrNoun ? irrPluralRoot : g.Plural(nounRoots[idx], true, nounClass[idx]);

        (string Foreign, string Swedish) Render(Spec s)
        {
            string? sa = s.SubjectAdj >= 0 ? adjectiveRoots[s.SubjectAdj] : null;
            string? oa = s.ObjectAdj >= 0 ? adjectiveRoots[s.ObjectAdj] : null;
            var foreign = g.Sentence(
                g.Np(NounForm(s.Subject, s.SubjectPlural), s.SubjectPlural, sa, isObject: false),
                g.Verb(verbRoots[s.Verb], s.SubjectPlural, s.Past, s.Neg, s.Verb == irrVerb ? irrPastRoot : null),
                g.Np(NounForm(s.Object, s.ObjectPlural), s.ObjectPlural, oa, isObject: true));

            string SvNp(Word noun, bool pl, Word? adj) => pl
                ? (adj is null ? noun.Pl : adj.Pl + " " + noun.Pl)
                : "en " + (adj is null ? "" : adj.Sg + " ") + noun.Sg;
            var v = verbs[s.Verb];
            var swedish = SvNp(nouns[s.Subject], s.SubjectPlural, s.SubjectAdj >= 0 ? adjectives[s.SubjectAdj] : null)
                + " " + (s.Past ? v.Past : v.Pres) + (s.Neg ? " inte" : "") + " "
                + SvNp(nouns[s.Object], s.ObjectPlural, s.ObjectAdj >= 0 ? adjectives[s.ObjectAdj] : null) + ".";
            return (foreign, char.ToUpper(swedish[0], CultureInfo.GetCultureInfo("sv-SE")) + swedish[1..]);
        }

        // The examples: built so that every word, and every rule, can be seen at work and compared with the same word without it.
        var specs = new List<Spec>
        {
            new(0, false, 0, false, 1, false),
            new(1, false, 0, false, 0, false),
            new(2, false, 1, false, 3, false),
            new(0, true,  1, false, 3, false),
            new(4, false, 2, false, 1, true),
            new(3, true,  0, false, 5, true),
            new(5, false, 2, false, 6, false),
            new(6, false, 1, false, 2, true),
        };
        if (g.Past)
        {
            specs[6] = specs[6] with { Past = true };
            specs[7] = specs[7] with { Past = true };
            specs.Add(new Spec(2, false, 0, true, 4, false));
        }
        if (g.Adjectives)
        {
            specs[2] = specs[2] with { SubjectAdj = 0 };
            specs[4] = specs[4] with { ObjectAdj = 1 };
            specs[5] = specs[5] with { SubjectAdj = 0 };
            specs[6] = specs[6] with { SubjectAdj = 2 };
            specs.Add(new Spec(1, false, 2, true, 6, true, ObjectAdj: 2));
        }
        if (g.Negation)
        {
            specs[1] = specs[1] with { Neg = true };
            specs[5] = specs[5] with { Neg = true };
            specs[8] = specs[8] with { Neg = true };
        }
        // which nouns are seen in the plural: only those may be used in the plural in a task, since a noun's sort cannot be guessed
        var pluralSeen = specs.SelectMany(sp => new[] { sp.SubjectPlural ? sp.Subject : -1, sp.ObjectPlural ? sp.Object : -1 }).Where(i => i >= 0).ToHashSet();
        if (g.Classes)
        {
            var inA = pluralSeen.Count(i => nounClass[i] == 0);
            if (inA < 2 || pluralSeen.Count - inA < 2) return null;
        }
        if (lv >= 8)
        {
            irrNoun = rng.Pick(pluralSeen.ToList());
            irrPluralRoot = NewRoot();
            irrVerb = rng.Int(3);
            irrPastRoot = NewRoot();
        }
        var examples = specs.Select(s => { var (f, sv) = Render(s); return new LingoExample(f, sv); }).ToList();

        // The tasks: new sentences with words and rules the examples have shown, but never a sentence that is already there.
        var seen = new HashSet<string>(examples.Select(e => e.Foreign));
        Spec? Make(bool subjectPlural, bool objectPlural, bool past, bool adjective, bool neg)
        {
            for (var tries = 0; tries < 120; tries++)
            {
                var subject = rng.Int(7);
                var obj = rng.Int(7);
                if (subject == obj) continue;
                if (g.Classes && ((subjectPlural && !pluralSeen.Contains(subject)) || (objectPlural && !pluralSeen.Contains(obj)))) continue;
                var adjIndex = adjective && g.Adjectives ? rng.Int(3) : -1;
                var spec = new Spec(subject, subjectPlural, rng.Int(3), past && g.Past, obj, objectPlural,
                    SubjectAdj: adjIndex >= 0 && rng.Chance(50) ? adjIndex : -1,
                    ObjectAdj: adjIndex >= 0 ? (adjIndex + 1) % 3 : -1, Neg: neg);
                if (adjective && g.Adjectives && spec.SubjectAdj < 0 && spec.ObjectAdj < 0) continue;
                var foreign = Render(spec).Foreign;
                if (!seen.Add(foreign)) continue;
                return spec;
            }
            return null;
        }

        var wanted = new (bool SubjectPlural, bool ObjectPlural, bool Past, bool Adjective, bool ToForeign, bool Neg)[]
        {
            (true,  false, false, false, true,  false),
            (false, true,  g.Past, false, true,  g.Negation),
            (false, false, g.Past, g.Adjectives, true,  false),
            (true,  true,  g.Past, g.Adjectives, false, g.Negation),
            (false, true,  g.Past, false, false, false),
        };
        var tasks = new List<LingoTask>();
        foreach (var w in wanted)
        {
            var spec = Make(w.SubjectPlural, w.ObjectPlural, w.Past, w.Adjective, w.Neg);
            if (spec is null) return null;
            var (foreign, swedish) = Render(spec);
            tasks.Add(w.ToForeign ? new LingoTask(swedish, true, foreign) : new LingoTask(foreign, false, swedish));
        }

        // Name, introduction, hints and the explanation shown afterwards.
        var (name, place) = Identity(date);
        var intro = $"{name} talas {place} av ett folk som aldrig har träffat en svensk. Kapitel 1: här är några meningar. Hitta mönstret och översätt resten.";

        var rules = new List<string>();
        rules.Add(g.Order switch
        {
            Order.SubjectObjectVerb => "Ordföljden är subjekt, objekt, verb.",
            Order.SubjectVerbObject => "Ordföljden är subjekt, verb, objekt.",
            _ => "Ordföljden är verb, subjekt, objekt.",
        });
        rules.Add(g.PluralPlace switch
        {
            Place.Prefix => $"Plural: «{g.PluralAffix}» sätts framför ordet.",
            Place.Reduplication => "Plural: ordets första stavelse sägs två gånger.",
            _ => $"Plural: «{g.PluralAffix}» sätts sist i ordet.",
        });
        if (g.Past) rules.Add(g.PastPlace switch
        {
            Place.Prefix => $"Dåtid: «{g.PastAffix}» sätts framför verbet.",
            Place.Particle => $"Dåtid: det lilla ordet «{g.PastAffix}» står före verbet.",
            _ => $"Dåtid: «{g.PastAffix}» sätts sist i verbet.",
        });
        if (g.ObjectMark) rules.Add($"Objektet får «{g.ObjectAffix}» sist i ordet. Subjektet står utan ändelse.");
        if (g.Adjectives) rules.Add(g.AdjectiveBefore ? "Adjektivet står före substantivet." : "Adjektivet står efter substantivet.");
        if (g.AdjectiveAgrees) rules.Add("Adjektivet böjs i plural precis som substantivet.");
        if (g.VerbAgrees) rules.Add($"Verbet får «{g.AgreeAffix}» sist när subjektet är i plural.");
        if (g.Negation) rules.Add(g.NegMode switch
        {
            NegMode.BeforeVerb => $"Nekande: det lilla ordet «{g.NegAffix}» står före verbet (som «inte»).",
            NegMode.AfterVerb => $"Nekande: det lilla ordet «{g.NegAffix}» står efter verbet (som «inte»).",
            _ => $"Nekande: «{g.NegAffix}» sätts sist i verbet (som «inte»).",
        });
        if (g.Classes) rules.Add(g.PluralPlace == Place.Prefix
            ? $"Substantiven är av två sorter. Vissa får «{g.PluralAffix}» framför i plural, andra «{g.PluralAffixB}». Vilken sort ett ord är syns bara i exemplen."
            : $"Substantiven är av två sorter. Vissa får «{g.PluralAffix}» sist i plural, andra «{g.PluralAffixB}». Vilken sort ett ord är syns bara i exemplen.");
        if (irrNoun >= 0) rules.Add($"Två ord är oregelbundna: pluralen av «{nounRoots[irrNoun]}» är «{irrPluralRoot}», och dåtiden av «{verbRoots[irrVerb]}» är «{irrPastRoot}».");

        var words = new List<LingoWord>();
        words.AddRange(nouns.Select((n, i) => new LingoWord(nounRoots[i], n.Sg)));
        words.AddRange(verbs.Select((v, i) => new LingoWord(verbRoots[i], v.Pres)));
        words.AddRange(adjectives.Select((a, i) => new LingoWord(adjectiveRoots[i], a.Sg)));
        if (irrNoun >= 0)
        {
            words.Add(new LingoWord(irrPluralRoot, nouns[irrNoun].Pl));
            words.Add(new LingoWord(irrPastRoot, verbs[irrVerb].Past));
        }

        var hints = new List<string>
        {
            "Börja med mening 1 och 2. Samma ord, men vad är det som byter plats?",
            lv >= 2
                ? "Leta efter ord som återkommer med något extra på. Vad betyder tillägget? Jämför med meningar där ordet saknar det."
                : "Leta efter ord som återkommer med något extra på. Vad betyder tillägget?",
        };
        var clue = words[rng.Int(nouns.Count)];
        hints.Add($"Ett ord gratis: «{clue.Foreign}» betyder «{clue.Swedish}».");

        return new LingoPuzzle(date, lv, name, intro, examples, tasks, hints, rules, words);
    }

    /// <summary>The people of the day: the same name and place for all three chapters, so they belong together.</summary>
    internal static (string Name, string Place) Identity(DateOnly date)
    {
        var rng = new Rng((ulong)(date.DayNumber + 1) * 0x2545F4914F6CDD1DUL);
        var consonants = rng.Shuffled("ptkbdgmnslrvhjf");
        var vowels = rng.Shuffled("aeiou").Take(4).ToList();
        var raw = NewName(rng, consonants.Skip(4).Take(7).ToList(), vowels);
        return (char.ToUpper(raw[0], CultureInfo.InvariantCulture) + raw[1..], rng.Pick(Places));
    }

    internal static string NewName(Rng rng, IReadOnlyList<char> consonants, IReadOnlyList<char> vowels)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < 3; i++) sb.Append(rng.Pick(consonants)).Append(rng.Pick(vowels));
        return sb.ToString();
    }
}
