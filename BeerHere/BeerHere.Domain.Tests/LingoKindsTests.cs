using BeerHere.Domain.Lingo;
using Xunit;

namespace BeerHere.Domain.Tests;

public class LingoKindsTests
{
    private const string Gap = "   =   ";
    // the signs of a reading task or of a gap task (signs, then the word with one syllable missing)
    private static string SignsOf(LingoTask t) => t.Prompt.Split(Gap)[0];
    private static string FilledWord(LingoTask t) => t.Prompt.Contains(Gap) ? t.Prompt.Split(Gap)[1].Replace("_", t.Answer) : t.Answer;

    private static readonly DateOnly Start = new(2026, 12, 28);

    private static IEnumerable<LingoTask> Typed(LingoPuzzle p) => p.Tasks.Where(t => t.Kind != LingoTaskKind.Match);

    /// <summary>The answer of a match task as the pairs it says: each item with the option that belongs to it.</summary>
    private static List<(string Item, string Option)> Pairs(LingoTask t) =>
        t.Answer.Split(',').Select((n, i) => (t.Items![i], t.Choices![int.Parse(n)])).ToList();

    [Fact]
    public void The_three_chapters_of_a_day_are_about_the_same_people()
    {
        for (var d = Start; d < Start.AddDays(60); d = d.AddDays(1))
        {
            var names = new[] { LingoKind.Sentences, LingoKind.Numbers, LingoKind.Script }.Select(k => LingoGenerator.For(d, null, k).LanguageName).Distinct().ToList();
            Assert.Single(names);
        }
    }

    [Fact]
    public void Every_number_puzzle_can_be_worked_out_from_its_examples()
    {
        for (var level = 1; level <= LingoGenerator.Levels; level++)
            for (var d = Start; d < Start.AddDays(150); d = d.AddDays(1))
            {
                var p = LingoGenerator.For(d, level, LingoKind.Numbers);
                var where = $"{d:yyyy-MM-dd} level {level}";
                Assert.Equal(LingoKind.Numbers, p.Kind);
                Assert.InRange(p.Examples.Count, 9, 17);
                var hasMatch = p.Tasks[^1].Kind == LingoTaskKind.Match;
                Assert.Equal(hasMatch ? 6 : 5, p.Tasks.Count);
                if (hasMatch) Assert.False(p.IsMath);

                var shownWords = p.Examples.SelectMany(e => e.Foreign.Split(' ')).ToHashSet();
                var shownNumbers = p.Examples.Select(e => e.Swedish).ToHashSet();
                foreach (var t in Typed(p))
                {
                    var words = t.ToForeign ? t.Answer : t.Prompt;
                    var number = t.ToForeign ? t.Prompt : t.Answer;
                    Assert.False(shownNumbers.Contains(number), $"{where}: {number} is already an example");
                    Assert.All(words.Split(' '), w => Assert.True(shownWords.Contains(w), $"{where}: «{w}» was never shown"));
                }
                // the pairing: words and figures that were never an example, made of words that were shown, with each figure once
                foreach (var (item, figure) in hasMatch ? Pairs(p.Tasks[^1]) : [])
                {
                    Assert.False(shownNumbers.Contains(figure), $"{where}: {figure} is already an example");
                    Assert.All(item.Split(' '), w => Assert.True(shownWords.Contains(w), $"{where}: «{w}» was never shown"));
                }
                if (hasMatch)
                {
                    Assert.InRange(p.Tasks[^1].Choices!.Count, 3, 4);
                    Assert.Equal(p.Tasks[^1].Choices!.Count, p.Tasks[^1].Choices!.Distinct().Count());
                }
                // the example numbers are real and the words are unique to a number
                Assert.Equal(p.Examples.Count, p.Examples.Select(e => e.Foreign).Distinct().Count());
                for (var i = 0; i < p.Tasks.Count; i++) Assert.True(p.Check(i, p.Tasks[i].Answer), where);
            }
    }

    [Fact]
    public void The_number_systems_use_many_different_bases()
    {
        for (var level = 1; level <= 5; level++)
        {
            var bases = new HashSet<int>();
            for (var d = Start; d < Start.AddDays(120); d = d.AddDays(1))
                bases.Add(LingoGenerator.For(d, level, LingoKind.Numbers).Words.Where(w => int.TryParse(w.Swedish, out _)).Max(w => int.Parse(w.Swedish)));
            Assert.True(bases.Count >= 3, $"level {level} only counts in {string.Join(", ", bases)}");
        }
    }

    [Fact]
    public void Number_puzzles_forgive_spacing_and_case_but_not_wrong_numbers()
    {
        var p = LingoGenerator.For(Start, 2, LingoKind.Numbers);
        var t = p.Tasks.First(x => !x.ToForeign);
        var i = p.Tasks.ToList().IndexOf(t);
        Assert.True(p.Check(i, "  " + t.Answer + " "));
        Assert.False(p.Check(i, (int.Parse(t.Answer) + 1).ToString()));
        var f = p.Tasks.First(x => x.ToForeign);
        var j = p.Tasks.ToList().IndexOf(f);
        Assert.True(p.Check(j, f.Answer.ToUpperInvariant().Replace(" ", "  ")));
    }

    [Fact]
    public void Every_script_puzzle_is_fair_and_has_one_right_choice()
    {
        for (var level = 1; level <= LingoGenerator.Levels; level++)
            for (var d = Start; d < Start.AddDays(150); d = d.AddDays(1))
            {
                var p = LingoGenerator.For(d, level, LingoKind.Script);
                var where = $"{d:yyyy-MM-dd} level {level}";
                Assert.Equal(LingoKind.Script, p.Kind);
                Assert.Equal(6, p.Tasks.Count);
                Assert.Equal(3, p.Tasks.Count(t => t.Choices is null));
                Assert.Equal(LingoTaskKind.Match, p.Tasks[^1].Kind);
                var exampleGlyphs = p.Examples.Select(e => e.Foreign).ToHashSet();
                foreach (var t in Typed(p))
                {
                    if (t.Choices is { } c)
                    {
                        Assert.Equal(4, c.Count);
                        Assert.Equal(4, c.Distinct().Count());
                        Assert.Contains(t.Answer, c);
                        Assert.DoesNotContain(c, exampleGlyphs.Contains);
                    }
                    else Assert.False(exampleGlyphs.Contains(SignsOf(t)), $"{where}: task is an example");
                }
                // levels 1-4: every syllable of every task word has been shown (a sign is learned from at least one example)
                if (level < 5)
                {
                    var shown = p.Examples.SelectMany(e => e.Foreign).ToHashSet();
                    foreach (var t in Typed(p)) foreach (var ch in t.Choices is null ? SignsOf(t) : t.Answer) Assert.True(shown.Contains(ch), $"{where}: sign never shown");
                    foreach (var (item, _) in Pairs(p.Tasks[^1])) foreach (var ch in item) Assert.True(shown.Contains(ch), $"{where}: sign in the pairing never shown");
                }
                for (var i = 0; i < p.Tasks.Count; i++) Assert.True(p.Check(i, p.Tasks[i].Answer), where);
                Assert.False(p.Check(3, "x"));
            }
    }

    [Fact]
    public void Script_decoding_forgives_case_and_spacing_and_choices_need_the_exact_sign()
    {
        var p = LingoGenerator.For(Start, 2, LingoKind.Script);
        var read = p.Tasks.First(t => t.Choices is null);
        var i = p.Tasks.ToList().IndexOf(read);
        Assert.True(p.Check(i, " " + read.Answer.ToUpperInvariant() + " "));
        var pick = p.Tasks.First(t => t.Choices is not null);
        var j = p.Tasks.ToList().IndexOf(pick);
        Assert.True(p.Check(j, pick.Answer));
        Assert.False(p.Check(j, pick.Choices!.First(c => c != pick.Answer)));
    }

    [Fact]
    public void Level_five_script_tasks_use_signs_that_were_never_shown_as_a_whole()
    {
        for (var d = Start; d < Start.AddDays(60); d = d.AddDays(1))
        {
            var p = LingoGenerator.For(d, 5, LingoKind.Script);
            var shown = p.Examples.SelectMany(e => e.Foreign).ToHashSet();
            Assert.Contains(Typed(p), t => (t.Choices is null ? SignsOf(t) : t.Answer).Any(ch => !shown.Contains(ch)));
        }
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void The_expert_script_levels_decode_exactly_as_the_rules_say(int level)
    {
        for (var d = Start; d < Start.AddDays(120); d = d.AddDays(1))
        {
            var p = LingoGenerator.For(d, level, LingoKind.Script);
            var signs = p.Words.ToDictionary(w => w.Foreign[0], w => w.Swedish);          // base sign -> syllable
            string Decode(string glyphs)
            {
                if (level >= 8) glyphs = new string(glyphs.Reverse().ToArray());
                var sb = new System.Text.StringBuilder();
                foreach (var ch in glyphs)
                {
                    var baseSign = (char)(ch & ~0xC0);
                    var syl = signs[baseSign];
                    sb.Append(syl);
                    if ((ch & 0x40) != 0) sb.Append(syl[^1]);
                    if (level >= 7 && (ch & 0x80) != 0) sb.Append('n');
                }
                return sb.ToString();
            }
            foreach (var e in p.Examples) Assert.Equal(e.Swedish, Decode(e.Foreign));
            foreach (var t in Typed(p)) Assert.Equal(t.Choices is null ? FilledWord(t) : t.Prompt, Decode(t.Choices is null ? SignsOf(t) : t.Answer));
            foreach (var (item, option) in Pairs(p.Tasks[^1])) Assert.Equal(option, Decode(item));
            // the extra dots are shown in the examples, at least twice each
            var all = string.Concat(p.Examples.Select(e => e.Foreign));
            Assert.True(all.Count(c => (c & 0x40) != 0) >= 2, $"{d:yyyy-MM-dd}: long vowel never shown");
            if (level >= 7) Assert.True(all.Count(c => (c & 0x80) != 0) >= 2, $"{d:yyyy-MM-dd}: closing n never shown");
            if (level == 6) Assert.DoesNotContain(all, c => (c & 0x80) != 0);
        }
    }
}
