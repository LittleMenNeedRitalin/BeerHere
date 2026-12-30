using BeerHere.Domain.Notifications;
using System.Globalization;

namespace BeerHere.Domain.Lingo;

/// <summary>
/// Makes the day's puzzle. The same date always gives the same puzzle (so every friend gets the same one), and every date gives a different language:
/// its sounds, words and grammar are drawn from the date. The day's level is the highest every day (see <see cref="LevelFor"/>); lower levels can be practised.
/// <list type="bullet">
/// <item>Level 1: word order, plural.</item>
/// <item>Level 2: + past tense.</item>
/// <item>Level 3: + a mark on the object.</item>
/// <item>Level 4: + adjectives (before or after the noun).</item>
/// <item>Level 5: + adjectives that agree in plural, and a verb that agrees with a plural subject.</item>
/// <item>Level 6: + negation.</item>
/// <item>Level 7: + two sorts of nouns with different plural endings (which sort a word is can only be seen in the examples).</item>
/// <item>Level 8: + one irregular plural and one irregular past tense.</item>
/// <item>Level 9: + all four extra features at once (the article, "my" and "your", the future and yes/no questions).</item>
/// <item>Level 10: + the verb also agrees with a plural object, with an ending of its own.</item>
/// <item>Level 11: + two irregular plurals, two irregular past tenses and an irregular adjective plural.</item>
/// <item>Level 12: + the object ending depends on the noun's sort, just as the plural does.</item>
/// </list>
/// Each language gets its own four "grammar" consonants that never occur inside ordinary words, so where an ending starts is always possible to see.
/// </summary>
public static class LingoGenerator
{
    public const int Levels = 12;

    /// <summary>The first day whose puzzles have the new kinds of tasks (gaps, matching, the word list). Earlier days keep their five plain tasks.</summary>
    public static readonly DateOnly NewTasksFrom = new(2026, 12, 23);

    /// <summary>The first day with the new tasks begins at this hour (Swedish time) instead of at midnight, so yesterday's puzzles can be finished.</summary>
    public const int NewTasksFromHour = 1;

    /// <summary>The day of the puzzle people are on right now. It is the Swedish date, except that the first new day only begins at <see cref="NewTasksFromHour"/>.</summary>
    public static DateOnly Today(DateTimeOffset now)
    {
        var date = SwedenTime.Today(now);
        return date == NewTasksFrom && SwedenTime.Hour(now) < NewTasksFromHour ? date.AddDays(-1) : date;
    }

    /// <summary>Bump to give every date a new language (names, words and grammar). Last bumped 2026-12-18.</summary>
    internal const ulong Edition = 2;

    /// <summary>The puzzles are for people who want a challenge: the hardest level every day, weekend or not. Lower levels can still be practised.</summary>
    public static int LevelFor(DayOfWeek day) => Levels;

    /// <summary>The puzzle for a date. Pass <paramref name="level"/> to practise at another difficulty than the weekday's.</summary>
    public static LingoPuzzle For(DateOnly date, int? level = null, LingoKind kind = LingoKind.Sentences)
    {
        // Days before the new task types are exactly as people played them (kept in V1), so old answers, streaks and the repetition still fit.
        if (date < NewTasksFrom) return V1.LingoGeneratorV1.For(date, level, kind);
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

    /// <summary>A Swedish noun with the forms the translations need: indefinite and definite, singular and plural. All are "en" words.</summary>
    private sealed record Word(string Sg, string Pl, string DefSg = "", string DefPl = "");
    private sealed record VerbSv(string Pres, string Past, string Inf);
    private sealed record AdjSv(string Sg, string Pl, string DefSg);

    private static readonly Word[] NounsSv =
    [
        new("katt", "katter", "katten", "katterna"), new("hund", "hundar", "hunden", "hundarna"), new("fisk", "fiskar", "fisken", "fiskarna"),
        new("fågel", "fåglar", "fågeln", "fåglarna"), new("bok", "böcker", "boken", "böckerna"), new("boll", "bollar", "bollen", "bollarna"),
        new("häst", "hästar", "hästen", "hästarna"), new("kråka", "kråkor", "kråkan", "kråkorna"), new("groda", "grodor", "grodan", "grodorna"),
        new("björn", "björnar", "björnen", "björnarna"), new("räv", "rävar", "räven", "rävarna"), new("mus", "möss", "musen", "mössen"),
        new("ko", "kor", "kon", "korna"), new("get", "getter", "geten", "getterna"), new("gris", "grisar", "grisen", "grisarna"),
        new("orm", "ormar", "ormen", "ormarna"), new("varg", "vargar", "vargen", "vargarna"), new("uggla", "ugglor", "ugglan", "ugglorna"),
        new("svan", "svanar", "svanen", "svanarna"), new("säl", "sälar", "sälen", "sälarna"), new("mås", "måsar", "måsen", "måsarna"),
        new("kanin", "kaniner", "kaninen", "kaninerna"),
    ];

    private static readonly VerbSv[] VerbsSv =
    [
        new("ser", "såg", "se"), new("jagar", "jagade", "jaga"), new("hör", "hörde", "höra"), new("tar", "tog", "ta"), new("hittar", "hittade", "hitta"),
        new("äter", "åt", "äta"), new("följer", "följde", "följa"), new("knuffar", "knuffade", "knuffa"), new("räddar", "räddade", "rädda"),
        new("väcker", "väckte", "väcka"), new("bär", "bar", "bära"), new("biter", "bet", "bita"), new("slår", "slog", "slå"), new("gillar", "gillade", "gilla"),
    ];

    private static readonly AdjSv[] AdjectivesSv =
    [
        new("stor", "stora", "stora"), new("liten", "små", "lilla"), new("röd", "röda", "röda"), new("snabb", "snabba", "snabba"),
        new("gammal", "gamla", "gamla"), new("glad", "glada", "glada"), new("svart", "svarta", "svarta"), new("hungrig", "hungriga", "hungriga"),
        new("tyst", "tysta", "tysta"), new("ung", "unga", "unga"), new("stark", "starka", "starka"), new("kall", "kalla", "kalla"),
    ];

    private static readonly string[] Places =
    [
        "vid en lugn flodmynning", "uppe på ett blåsigt berg", "på en liten ö", "i en dal full av äppelträd", "bakom en mycket lång mur", "mitt i en stor skog",
    ];

    // ----- the made-up language -----

    private enum Order { SubjectObjectVerb, SubjectVerbObject, VerbSubjectObject }
    private enum Place { Suffix, Prefix, Reduplication, Particle }
    private enum NegMode { BeforeVerb, AfterVerb, Suffix }
    private enum Extra { Definite, Possessive, Future, Question }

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
        public bool ClassObject;
        public bool Past, ObjectMark, Adjectives, AdjectiveBefore, AdjectiveAgrees, VerbAgrees, ObjectAgrees, Negation, Classes;
        public bool Definite, Possessive, Future, Question, QuestionAtStart;
        public Place DefPlace, FuturePlace;
        public bool DefAssimilate;        // the article "ul-" turns into "um-", "us-" ... before some sounds, like il-/is- in Maltese
        public char DefLetter, DefVowel;
        public HashSet<char> Sun = [];
        public string DefAffix = "", PossMineAffix = "", PossYourAffix = "", FutureAffix = "", QuestionWord = "";
        public string PluralAffix = "", PastAffix = "", ObjectAffix = "", AgreeAffix = "", NegAffix = "", PluralAffixB = "", ObjAgreeAffix = "", ObjectAffixB = "";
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
        public string Np(string noun, bool plural, string? adjRoot, bool isObject, int det = 0, string? adjPlural = null, int cls = 0)
        {
            // det: 0 none, 1 definite, 2 "my", 3 "your". These come before the object ending.
            noun = det switch
            {
                1 => DefAssimilate ? DefVowel.ToString() + (Sun.Contains(noun[0]) ? noun[0] : DefLetter) + "-" + noun : DefPlace == Place.Prefix ? DefAffix + noun : noun + DefAffix,
                2 => noun + PossMineAffix,
                3 => noun + PossYourAffix,
                _ => noun,
            };
            if (isObject && ObjectMark) noun += ClassObject && cls == 1 ? ObjectAffixB : ObjectAffix;
            if (adjRoot is null) return noun;
            var adj = AdjectiveAgrees ? (plural && adjPlural is not null ? adjPlural : Plural(adjRoot, plural)) : adjRoot;
            return AdjectiveBefore ? adj + " " + noun : noun + " " + adj;
        }

        public string Verb(string root, bool subjectPlural, bool past, bool negated = false, string? irregularPast = null, bool future = false, bool objectPlural = false)
        {
            var form = past && irregularPast is not null ? irregularPast : root;
            if (VerbAgrees && subjectPlural) form += AgreeAffix;
            if (ObjectAgrees && objectPlural) form += ObjAgreeAffix;
            if (past && irregularPast is null)
                form = PastPlace switch
                {
                    Place.Prefix => PastAffix + form,
                    Place.Particle => PastAffix + " " + form,
                    _ => form + PastAffix,
                };
            if (future)
                form = FuturePlace switch
                {
                    Place.Prefix => FutureAffix + form,
                    Place.Particle => FutureAffix + " " + form,
                    _ => form + FutureAffix,
                };
            if (!negated) return form;
            return NegMode switch
            {
                NegMode.BeforeVerb => NegAffix + " " + form,
                NegMode.AfterVerb => form + " " + NegAffix,
                _ => form + NegAffix,
            };
        }

        public string Sentence(string subject, string verb, string obj, bool question = false)
        {
            var s = Order switch
            {
                Order.SubjectObjectVerb => $"{subject} {obj} {verb}",
                Order.SubjectVerbObject => $"{subject} {verb} {obj}",
                _ => $"{verb} {subject} {obj}",
            };
            return !question ? s : QuestionAtStart ? QuestionWord + " " + s : s + " " + QuestionWord;
        }
    }

    /// <summary>One sentence, described by which words it uses. Roots are the made-up words, indexes point into the day's chosen vocabulary.</summary>
    private sealed record Spec(int Subject, bool SubjectPlural, int Verb, bool Past, int Object, bool ObjectPlural, int SubjectAdj = -1, int ObjectAdj = -1, bool Neg = false,
        bool Future = false, int SubjectDet = 0, int ObjectDet = 0, bool Question = false);

    private static LingoPuzzle? TryBuild(DateOnly date, int lv, int salt)
    {
        var rng = new Rng((ulong)(date.DayNumber + 1) * 0x9E3779B1UL + LingoGenerator.Edition * 0x632BE59BD9B4E019UL + (ulong)salt * 7919UL + (ulong)lv * 104729UL);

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
            Order = (Order)(date.DayNumber % 3),   // two days in a row never share a word order
            PluralPlace = new[] { Place.Suffix, Place.Prefix, Place.Reduplication }[date.DayNumber / 3 % 3],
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

        // Extra features, a few more per level, chosen by the date. Each has its own ending that no other uses.
        var extraCount = lv switch { 1 => 0, 2 or 3 => 1, 4 or 5 => 2, 6 or 7 or 8 => 3, _ => 4 };
        var extras = rng.Shuffled(new[] { Extra.Definite, Extra.Possessive, Extra.Future, Extra.Question }).Take(extraCount).ToList();
        var taken = new HashSet<string> { g.PluralAffix, g.PastAffix, g.ObjectAffix, g.AgreeAffix, g.NegAffix, g.PluralAffixB };
        string ExtraAffix()
        {
            while (true)
            {
                var a = reserved[rng.Int(reserved.Count)].ToString() + rng.Pick(vowels);
                if (taken.Add(a)) return a;
            }
        }
        foreach (var ex in extras)
        {
            switch (ex)
            {
                case Extra.Definite:
                    g.Definite = true; g.DefPlace = rng.Chance(50) ? Place.Prefix : Place.Suffix; g.DefAffix = ExtraAffix();
                    if (lv >= 6 && g.PluralPlace != Place.Prefix && rng.Chance(60))
                    {
                        g.DefAssimilate = true; g.DefPlace = Place.Prefix;
                        g.DefLetter = g.DefAffix[0]; g.DefVowel = g.DefAffix[1]; g.DefAffix = g.DefVowel.ToString() + g.DefLetter + "-";
                    }
                    break;
                case Extra.Possessive: g.Possessive = true; g.PossMineAffix = ExtraAffix(); g.PossYourAffix = ExtraAffix(); break;
                case Extra.Future: g.Future = true; g.FuturePlace = rng.Pick(new[] { Place.Suffix, Place.Prefix, Place.Particle }); g.FutureAffix = ExtraAffix(); break;
                default: g.Question = true; g.QuestionAtStart = rng.Chance(50); g.QuestionWord = ExtraAffix(); break;
            }
        }

        if (lv >= 10) { g.ObjectAgrees = true; g.ObjAgreeAffix = ExtraAffix(); }
        if (lv >= 12) { g.ClassObject = true; g.ObjectAffixB = ExtraAffix(); }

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

        // the article changes before some of the sounds: the nouns the examples show it with must tell both kinds apart
        if (g.DefAssimilate)
        {
            char f0 = nounRoots[0][0], f2 = nounRoots[2][0], f5 = nounRoots[5][0];
            if (f0 == f2 || f0 == f5 || f2 == f5) return null;
            g.Sun = [f0, f2];
        }
        var nounClass = nouns.Select(_ => g.Classes ? rng.Int(2) : 0).ToArray();
        var irrNouns = new Dictionary<int, string>();   // noun index -> its irregular plural
        var irrVerbs = new Dictionary<int, string>();   // verb index -> its irregular past tense
        var irrAdjs = new Dictionary<int, string>();    // adjective index -> its irregular plural
        string? IrrPast(int vi) => irrVerbs.TryGetValue(vi, out var p) ? p : null;
        string? IrrAdjPlural(int ai) => ai >= 0 && irrAdjs.TryGetValue(ai, out var p) ? p : null;

        string NounForm(int idx, bool plural) =>
            !plural ? nounRoots[idx] : irrNouns.TryGetValue(idx, out var irr) ? irr : g.Plural(nounRoots[idx], true, nounClass[idx]);

        (string Foreign, string Swedish) Render(Spec s)
        {
            string? sa = s.SubjectAdj >= 0 ? adjectiveRoots[s.SubjectAdj] : null;
            string? oa = s.ObjectAdj >= 0 ? adjectiveRoots[s.ObjectAdj] : null;
            var foreign = g.Sentence(
                g.Np(NounForm(s.Subject, s.SubjectPlural), s.SubjectPlural, sa, isObject: false, s.SubjectDet, IrrAdjPlural(s.SubjectAdj), nounClass[s.Subject]),
                g.Verb(verbRoots[s.Verb], s.SubjectPlural, s.Past, s.Neg, IrrPast(s.Verb), s.Future, s.ObjectPlural),
                g.Np(NounForm(s.Object, s.ObjectPlural), s.ObjectPlural, oa, isObject: true, s.ObjectDet, IrrAdjPlural(s.ObjectAdj), nounClass[s.Object]),
                s.Question);

            // Swedish noun phrase: "en stor katt", "katten", "den stora katten", "de små katterna", "min lilla katt", "mina hundar".
            string SvNp(Word noun, bool pl, AdjSv? adj, int det)
            {
                var n = det == 1 ? (pl ? noun.DefPl : noun.DefSg) : (pl ? noun.Pl : noun.Sg);
                if (det == 0) return pl ? (adj is null ? "" : adj.Pl + " ") + n : "en " + (adj is null ? "" : adj.Sg + " ") + n;
                var head = det == 1 ? (pl ? "de" : "den") : det == 2 ? (pl ? "mina" : "min") : (pl ? "dina" : "din");
                if (det == 1 && adj is null) return n;
                return det == 1
                    ? head + " " + (pl ? adj!.Pl : adj!.DefSg) + " " + n
                    : head + " " + (adj is null ? "" : (pl ? adj.Pl : adj.DefSg) + " ") + n;
            }
            var v = verbs[s.Verb];
            var subj = SvNp(nouns[s.Subject], s.SubjectPlural, s.SubjectAdj >= 0 ? adjectives[s.SubjectAdj] : null, s.SubjectDet);
            var obj = SvNp(nouns[s.Object], s.ObjectPlural, s.ObjectAdj >= 0 ? adjectives[s.ObjectAdj] : null, s.ObjectDet);
            var inte = s.Neg ? " inte" : "";
            string swedish;
            if (s.Future)
                swedish = s.Question ? $"kommer {subj}{inte} att {v.Inf} {obj}?" : $"{subj} kommer{inte} att {v.Inf} {obj}.";
            else
            {
                var form = s.Past ? v.Past : v.Pres;
                swedish = s.Question ? $"{form} {subj}{inte} {obj}?" : $"{subj} {form}{inte} {obj}.";
            }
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
        if (g.Definite)
        {
            specs[1] = specs[1] with { ObjectDet = 1 };
            specs[6] = specs[6] with { SubjectDet = 1 };
            specs[7] = specs[7] with { ObjectDet = 1 };
        }
        if (g.Possessive)
        {
            specs[0] = specs[0] with { SubjectDet = 2 };
            specs[2] = specs[2] with { ObjectDet = 3 };
            specs[4] = specs[4] with { ObjectDet = 2 };
            specs[5] = specs[5] with { SubjectDet = 3 };
        }
        if (g.Future)
        {
            specs[2] = specs[2] with { Future = true };
            specs[4] = specs[4] with { Future = true };
        }
        if (g.Question)
        {
            specs[3] = specs[3] with { Question = true };
            specs[6] = specs[6] with { Question = true };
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
            var n0 = rng.Pick(pluralSeen.ToList());
            irrNouns[n0] = NewRoot();
            var v0 = rng.Int(3);
            irrVerbs[v0] = NewRoot();
            if (lv >= 11)
            {
                // two of each, and an adjective that does not take the plural ending either
                irrNouns[rng.Pick(pluralSeen.Where(i => i != n0).ToList())] = NewRoot();
                irrVerbs[rng.Pick(Enumerable.Range(0, 3).Where(i => i != v0).ToList())] = NewRoot();
                if (g.Adjectives) irrAdjs[rng.Pick(new[] { 0, 2 })] = NewRoot();   // one the examples show in both the singular and the plural
            }
        }
        var examples = specs.Select(s => { var (f, sv) = Render(s); return new LingoExample(f, sv); }).ToList();
        // first letters of the nouns seen with the article: a task may only use a noun whose first letter is among them
        var defSeen = new HashSet<char>();
        foreach (var sp in specs)
        {
            if (sp.SubjectDet == 1) defSeen.Add(NounForm(sp.Subject, sp.SubjectPlural)[0]);
            if (sp.ObjectDet == 1) defSeen.Add(NounForm(sp.Object, sp.ObjectPlural)[0]);
        }

        // The tasks: new sentences with words and rules the examples have shown, but never a sentence that is already there.
        var seen = new HashSet<string>(examples.Select(e => e.Foreign));
        Spec? Make(bool subjectPlural, bool objectPlural, bool past, bool adjective, bool neg, Extra? extra = null)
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
                var onSubject = rng.Chance(50);
                var det = extra == Extra.Possessive ? 2 + rng.Int(2) : 1;
                spec = extra switch
                {
                    Extra.Definite or Extra.Possessive => onSubject ? spec with { SubjectDet = det } : spec with { ObjectDet = det },
                    Extra.Future => spec with { Future = true, Past = false },
                    Extra.Question => spec with { Question = true },
                    _ => spec,
                };
                if (g.DefAssimilate && extra == Extra.Definite)
                {
                    var first = onSubject ? NounForm(spec.Subject, spec.SubjectPlural)[0] : NounForm(spec.Object, spec.ObjectPlural)[0];
                    if (!defSeen.Contains(first)) continue;
                }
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
        // each extra feature gets a task of its own, folded into one of the five (first the ones that go into the foreign language)
        var extraTask = new[] { 0, 3, 1, 2 };
        var tasks = new List<LingoTask>();
        for (var wi = 0; wi < 4; wi++)
        {
            var w = wanted[wi];
            var extraIdx = Array.IndexOf(extraTask, wi);
            var spec = Make(w.SubjectPlural, w.ObjectPlural, w.Past, w.Adjective, w.Neg, extraIdx >= 0 && extraIdx < extras.Count ? extras[extraIdx] : null);
            if (spec is null) return null;
            var (foreign, swedish) = Render(spec);
            tasks.Add(w.ToForeign ? new LingoTask(swedish, true, foreign) : new LingoTask(foreign, false, swedish));
        }

        // A gap: a sentence with its verb missing, to be picked among the other verbs and tenses. The translation is shown, so only one word fits.
        LingoTask? gap = null;
        for (var tries = 0; tries < 80 && gap is null && lv >= 2; tries++)
        {
            var gs = Make(rng.Chance(50), rng.Chance(50), g.Past, g.Adjectives && rng.Chance(50), g.Negation && rng.Chance(30));
            if (gs is null) continue;
            var (gForeign, gSwedish) = Render(gs);
            var gWords = gForeign.Split(' ');
            var others = new List<Spec>();
            for (var v = 0; v < 3; v++) if (v != gs.Verb) others.Add(gs with { Verb = v });
            var verbSentences = others.Select(o => Render(o).Foreign.Split(' ')).ToList();
            var at = Enumerable.Range(0, gWords.Length).Where(i => verbSentences.All(o => o.Length == gWords.Length && o[i] != gWords[i])).ToList();
            if (at.Count != 1 || verbSentences.Any(o => Enumerable.Range(0, gWords.Length).Count(i => o[i] != gWords[i]) != 1)) continue;
            var pos = at[0];
            var options = new List<string> { gWords[pos] };
            options.AddRange(verbSentences.Select(o => o[pos]));
            if (g.Past)
            {
                var other = Render(gs with { Past = !gs.Past }).Foreign.Split(' ');
                if (other.Length == gWords.Length && Enumerable.Range(0, gWords.Length).Count(i => other[i] != gWords[i]) == 1 && other[pos] != gWords[pos]) options.Add(other[pos]);
            }
            if (options.Distinct().Count() != options.Count || options.Count < 3) continue;
            var shown = gWords.Select((x, i) => i == pos ? "_" : x);
            gap = new LingoTask(gSwedish + "\n" + string.Join(' ', shown), false, gWords[pos], rng.Shuffled(options), LingoTaskKind.Gap);
        }
        if (gap is null)
        {
            var w = wanted[4];
            var spec = Make(w.SubjectPlural, w.ObjectPlural, w.Past, w.Adjective, w.Neg);
            if (spec is null) return null;
            var (foreign, swedish) = Render(spec);
            gap = new LingoTask(foreign, false, swedish);
        }
        tasks.Add(gap);

        // A match: four new sentences to pair with their translations
        var matchWanted = new (bool SubjectPlural, bool ObjectPlural, bool Past, bool Adjective, bool Neg)[]
        {
            (false, false, g.Past, false, false), (true, false, false, g.Adjectives, false), (false, true, g.Past, false, g.Negation), (true, true, false, false, false),
        };
        var pairs = new List<(string, string)>();
        foreach (var mw in matchWanted)
        {
            var ms = Make(mw.SubjectPlural, mw.ObjectPlural, mw.Past, mw.Adjective, mw.Neg);
            if (ms is null) return null;
            var (mf, msw) = Render(ms);
            pairs.Add((mf, msw));
        }
        if (pairs.Select(p => p.Item2).Distinct().Count() != pairs.Count) return null;
        tasks.Add(MatchTask(rng, pairs));

        // A word list with holes, like a page from a dictionary: the missing forms follow from the rules and the words that are there.
        var dictNounPool = rng.Shuffled(Enumerable.Range(0, nouns.Count));
        var dictVerbPool = rng.Shuffled(Enumerable.Range(0, verbs.Count));
        if (lv >= 11)
        {
            // with so many irregular words, the list has to leave them out, or there is nothing left to work out
            dictNounPool = dictNounPool.OrderBy(i => irrNouns.ContainsKey(i) ? 1 : 0).ToList();
            dictVerbPool = dictVerbPool.OrderBy(i => irrVerbs.ContainsKey(i) ? 1 : 0).ToList();
        }
        var dictNouns = dictNounPool.Take(5).ToList();
        var dictVerbs = dictVerbPool.Take(2).ToList();
        var rows = new List<(string Foreign, string Swedish, bool Derived)>();
        foreach (var ni in dictNouns)
        {
            rows.Add((NounForm(ni, false), nouns[ni].Sg, false));
            var plainPlural = !irrNouns.ContainsKey(ni) && (!g.Classes || pluralSeen.Contains(ni));
            rows.Add((NounForm(ni, true), nouns[ni].Pl, plainPlural));
        }
        foreach (var vi in dictVerbs)
        {
            rows.Add((g.Verb(verbRoots[vi], false, false, false, null, false), verbs[vi].Pres, false));
            if (g.Past) rows.Add((g.Verb(verbRoots[vi], false, true, false, IrrPast(vi), false), verbs[vi].Past, !irrVerbs.ContainsKey(vi)));
        }
        var derived = rng.Shuffled(Enumerable.Range(0, rows.Count).Where(r => rows[r].Derived).ToList());
        if (derived.Count >= 3)
        {
            var blanks = derived.Take(Math.Min(4, derived.Count)).ToList();
            var order = Enumerable.Range(0, rows.Count).OrderBy(r => rows[r].Foreign, StringComparer.Ordinal).ToList();
            var lines = new List<string>();
            var answers = new List<string>();
            // the first holes are the foreign word (given the Swedish), the next the Swedish (given the foreign word), taking turns
            var blankNo = blanks.ToDictionary(r => r, r => blanks.IndexOf(r));
            foreach (var r in order)
            {
                if (!blankNo.TryGetValue(r, out var no)) lines.Add(rows[r].Foreign + "|" + rows[r].Swedish);
                else if (no % 2 == 0) lines.Add("{" + no + "}|" + rows[r].Swedish);
                else lines.Add(rows[r].Foreign + "|{" + no + "}");
            }
            foreach (var r in blanks) answers.Add(blankNo[r] % 2 == 0 ? rows[r].Foreign : rows[r].Swedish);
            tasks.Add(new LingoTask("", false, string.Join('|', answers), null, LingoTaskKind.Dictionary, lines));
        }

        // Name, introduction, hints and the explanation shown afterwards.
        var (name, place) = Identity(date);
        var intro = Intro(date, 1, name, place);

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
        if (g.ClassObject) rules.Add($"Objektet får «{g.ObjectAffix}» eller «{g.ObjectAffixB}» sist i ordet, beroende på substantivets sort (samma sorter som vid plural). Subjektet står utan ändelse.");
        else if (g.ObjectMark) rules.Add($"Objektet får «{g.ObjectAffix}» sist i ordet. Subjektet står utan ändelse.");
        if (g.Adjectives) rules.Add(g.AdjectiveBefore ? "Adjektivet står före substantivet." : "Adjektivet står efter substantivet.");
        if (g.AdjectiveAgrees) rules.Add("Adjektivet böjs i plural precis som substantivet.");
        if (g.VerbAgrees) rules.Add($"Verbet får «{g.AgreeAffix}» sist när subjektet är i plural.");
        if (g.ObjectAgrees) rules.Add($"Verbet får också «{g.ObjAgreeAffix}» sist (före dåtidens och framtidens ändelser) när objektet är i plural.");
        if (g.Negation) rules.Add(g.NegMode switch
        {
            NegMode.BeforeVerb => $"Nekande: det lilla ordet «{g.NegAffix}» står före verbet (som «inte»).",
            NegMode.AfterVerb => $"Nekande: det lilla ordet «{g.NegAffix}» står efter verbet (som «inte»).",
            _ => $"Nekande: «{g.NegAffix}» sätts sist i verbet (som «inte»).",
        });
        var objectAfter = g.ObjectMark ? " Objektändelsen kommer efter." : "";
        if (g.Definite && g.DefAssimilate) rules.Add($"Bestämd form (som «katten» eller «den stora katten»): «{g.DefAffix}» sätts framför substantivet. Men före vissa ljud ändras bokstaven närmast ordet i «{g.DefAffix.TrimEnd('-')}» så att den blir densamma som ordets första bokstav.{objectAfter}");
        else if (g.Definite) rules.Add(g.DefPlace == Place.Prefix
            ? $"Bestämd form (som «katten» eller «den stora katten»): «{g.DefAffix}» sätts framför substantivet.{objectAfter}"
            : $"Bestämd form (som «katten» eller «den stora katten»): «{g.DefAffix}» sätts sist i substantivet.{objectAfter}");
        if (g.Possessive) rules.Add($"Ägande: «{g.PossMineAffix}» sist i substantivet betyder «min» eller «mina», «{g.PossYourAffix}» betyder «din» eller «dina».{objectAfter}");
        if (g.Future) rules.Add(g.FuturePlace switch
        {
            Place.Prefix => $"Framtid (som «kommer att»): «{g.FutureAffix}» sätts framför verbet.",
            Place.Particle => $"Framtid (som «kommer att»): det lilla ordet «{g.FutureAffix}» står före verbet.",
            _ => $"Framtid (som «kommer att»): «{g.FutureAffix}» sätts sist i verbet.",
        });
        if (g.Question) rules.Add(g.QuestionAtStart
            ? $"Ja/nej-frågor börjar med det lilla ordet «{g.QuestionWord}»."
            : $"Ja/nej-frågor slutar med det lilla ordet «{g.QuestionWord}».");
        if (g.Classes) rules.Add(g.PluralPlace == Place.Prefix
            ? $"Substantiven är av två sorter. Vissa får «{g.PluralAffix}» framför i plural, andra «{g.PluralAffixB}». Vilken sort ett ord är syns bara i exemplen."
            : $"Substantiven är av två sorter. Vissa får «{g.PluralAffix}» sist i plural, andra «{g.PluralAffixB}». Vilken sort ett ord är syns bara i exemplen.");
        if (irrNouns.Count == 1)
        {
            var (ni, nr) = irrNouns.Single(); var (vi, vr) = irrVerbs.Single();
            rules.Add($"Två ord är oregelbundna: pluralen av «{nounRoots[ni]}» är «{nr}», och dåtiden av «{verbRoots[vi]}» är «{vr}».");
        }
        else if (irrNouns.Count > 1)
        {
            var parts = irrNouns.Select(kv => $"pluralen av «{nounRoots[kv.Key]}» är «{kv.Value}»")
                .Concat(irrVerbs.Select(kv => $"dåtiden av «{verbRoots[kv.Key]}» är «{kv.Value}»"))
                .Concat(irrAdjs.Select(kv => $"pluralen av adjektivet «{adjectiveRoots[kv.Key]}» är «{kv.Value}»"));
            rules.Add($"Flera ord är oregelbundna: {string.Join(", ", parts)}.");
        }

        var words = new List<LingoWord>();
        words.AddRange(nouns.Select((n, i) => new LingoWord(nounRoots[i], n.Sg)));
        words.AddRange(verbs.Select((v, i) => new LingoWord(verbRoots[i], v.Pres)));
        words.AddRange(adjectives.Select((a, i) => new LingoWord(adjectiveRoots[i], a.Sg)));
        foreach (var kv in irrNouns) words.Add(new LingoWord(kv.Value, nouns[kv.Key].Pl));
        foreach (var kv in irrVerbs) words.Add(new LingoWord(kv.Value, verbs[kv.Key].Past));
        foreach (var kv in irrAdjs) words.Add(new LingoWord(kv.Value, adjectives[kv.Key].Pl));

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

    /// <summary>The opening line of a chapter. A different one every day (lead-in and instruction step with the date).</summary>
    internal static string Intro(DateOnly date, int chapter, string name, string place)
    {
        var up = char.ToUpper(place[0], CultureInfo.InvariantCulture) + place[1..];
        string[] leads = chapter switch
        {
            1 =>
            [
                $"Så här låter {name}, språket {place}.",
                $"{up} pratar man {name}.",
                $"Folket {place} talar {name}.",
                $"Du har hamnat {place}, där man pratar {name}.",
                $"{name} är språket {place}.",
                $"Lyssna på folket {place}: de talar {name}.",
                $"Här kommer en hälsning på {name} från folket {place}.",
                $"Ingen utanför har hört {name}, språket {place}.",
            ],
            2 =>
            [
                $"Så räknar man på {name}, språket {place}.",
                $"Folket {place} räknar på sitt eget sätt.",
                $"{up} räknar man på {name}.",
                $"Siffrorna på {name}, språket {place}, följer ett system.",
                $"{name} har sitt eget sätt att räkna, {place}.",
                $"Ta reda på hur de räknar {place}.",
                $"{up} har talen på {name} ett eget system.",
            ],
            _ =>
            [
                $"Så skriver man på {name}, språket {place}.",
                $"Folket {place} skriver med egna tecken.",
                $"{up} skriver man {name} med sina egna tecken.",
                $"{name}, språket {place}, har sin egen skrift.",
                $"{name} skrivs med tecken du aldrig sett.",
                $"Titta på skriften {place}, den hör till {name}.",
                $"Hur skriver man {name}? {up} har de en egen skrift.",
            ],
        };
        string[] tails = chapter switch
        {
            1 =>
            [
                "Kapitel 1: kolla meningarna, hitta mönstret och översätt de nya.",
                "Kapitel 1: meningar med svenskan under. Knäck mönstret och översätt resten.",
                "Kapitel 1: läs exemplen, lista ut reglerna och översätt de nya meningarna.",
                "Kapitel 1: vad är det som återkommer? Hitta mönstret och översätt de nya.",
                "Kapitel 1: studera meningarna, hitta reglerna och översätt resten.",
            ],
            2 =>
            [
                "Kapitel 2: titta på talen, hitta systemet och skriv resten.",
                "Kapitel 2: orden först, siffrorna under. Lista ut hur de hänger ihop.",
                "Kapitel 2: räkna ut hur talen byggs och fyll i de som saknas.",
                "Kapitel 2: siffror och ord hör ihop. Hitta kopplingen och fyll i resten.",
            ],
            _ =>
            [
                "Kapitel 3: jämför tecknen med orden, räkna ut vad de betyder och läs resten.",
                "Kapitel 3: varje tecken betyder något. Lista ut vad och läs de nya orden.",
                "Kapitel 3: se hur tecknen hänger ihop med ljuden och knäck resten.",
                "Kapitel 3: tecknen följer ett mönster. Hitta det och läs resten.",
            ],
        };
        // Stepping both lists by the day number: two days in a row never share an opening, and the pair repeats only after leads x tails days.
        var day = date.DayNumber;
        return leads[day % leads.Length] + " " + tails[day % tails.Length];
    }

    private const string NameConsonants = "ptkbdgmnslrvhjf";
    private const string NameVowels = "aeiou";

    /// <summary>
    /// The people of the day: the same name and place for all three chapters, so they belong together.
    /// The name is a step through all 75^3 three-syllable names (a step that shares no factor with the count), so no two days within
    /// more than a thousand years share a name, and two days in a row look nothing alike. The place cycles, so it is never the same two days running.
    /// </summary>
    internal static (string Name, string Place) Identity(DateOnly date)
    {
        const long syllables = 75, names = syllables * syllables * syllables;
        var index = (long)((((ulong)date.DayNumber + Edition * 7919UL) * 100003UL) % (ulong)names);
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            var s = (int)(index % syllables);
            index /= syllables;
            sb.Append(NameConsonants[s % NameConsonants.Length]).Append(NameVowels[s / NameConsonants.Length]);
        }
        var raw = sb.ToString();
        return (char.ToUpper(raw[0], CultureInfo.InvariantCulture) + raw[1..], Places[(date.DayNumber + (int)Edition) % Places.Length]);
    }

    /// <summary>A task of pairing: the items are shown in order, the options shuffled, and the answer tells which option belongs to each item (such as "2,0,3,1").</summary>
    internal static LingoTask MatchTask(Rng rng, IReadOnlyList<(string Item, string Option)> pairs)
    {
        var options = rng.Shuffled(pairs.Select(p => p.Option));
        var answer = string.Join(',', pairs.Select(p => options.IndexOf(p.Option)));
        return new LingoTask("", false, answer, options, LingoTaskKind.Match, pairs.Select(p => p.Item).ToList());
    }

    internal static string NewName(Rng rng, IReadOnlyList<char> consonants, IReadOnlyList<char> vowels)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < 3; i++) sb.Append(rng.Pick(consonants)).Append(rng.Pick(vowels));
        return sb.ToString();
    }
}
