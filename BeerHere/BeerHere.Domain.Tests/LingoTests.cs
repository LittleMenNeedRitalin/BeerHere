using BeerHere.Domain.Lingo;
using Xunit;

namespace BeerHere.Domain.Tests;

public class LingoTests
{
    private static readonly DateOnly Monday = new(2026, 12, 28);

    [Fact]
    public void The_same_date_always_gives_the_same_puzzle()
    {
        var a = LingoGenerator.For(Monday);
        var b = LingoGenerator.For(Monday);
        Assert.Equal(a.LanguageName, b.LanguageName);
        Assert.Equal(a.Examples, b.Examples);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(a.Tasks), System.Text.Json.JsonSerializer.Serialize(b.Tasks));
    }

    [Fact]
    public void Every_day_of_two_years_is_a_different_language()
    {
        var seen = new HashSet<string>();
        for (var d = Monday; d < Monday.AddDays(730); d = d.AddDays(1))
        {
            var p = LingoGenerator.For(d);
            Assert.True(seen.Add(string.Join("|", p.Examples.Take(4).Select(e => e.Foreign))), $"{d:yyyy-MM-dd} repeats an earlier day");
        }
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 6)]
    [InlineData(DayOfWeek.Tuesday, 7)]
    [InlineData(DayOfWeek.Wednesday, 8)]
    [InlineData(DayOfWeek.Friday, 9)]
    [InlineData(DayOfWeek.Saturday, 10)]
    [InlineData(DayOfWeek.Sunday, 10)]
    public void Difficulty_follows_the_weekday(DayOfWeek day, int level)
    {
        var date = Monday; while (date.DayOfWeek != day) date = date.AddDays(1);
        Assert.Equal(level, LingoGenerator.For(date).Level);
    }

    [Fact]
    public void Every_puzzle_is_complete_and_fair()
    {
        for (var level = 1; level <= LingoGenerator.Levels; level++)
            for (var d = Monday; d < Monday.AddDays(200); d = d.AddDays(1))
            {
                var p = LingoGenerator.For(d, level);
                var where = $"{d:yyyy-MM-dd} level {level}";

                Assert.InRange(p.Examples.Count, 8, 11);
                Assert.Equal(7, p.Tasks.Count);
                Assert.Equal(3, p.Tasks.Count(t => t.ToForeign));
                Assert.Equal(new[] { LingoTaskKind.Translate, LingoTaskKind.Translate, LingoTaskKind.Translate, LingoTaskKind.Translate, (level is >= 2 and <= 6 || p.Tasks[4].Kind == LingoTaskKind.Gap) ? LingoTaskKind.Gap : LingoTaskKind.Translate, LingoTaskKind.Match, LingoTaskKind.Dictionary }, p.Tasks.Select(t => t.Kind));

                // no task is an example, and no task repeats
                var exampleSentences = p.Examples.Select(e => e.Foreign).ToHashSet();
                var exampleSwedish = p.Examples.Select(e => e.Swedish).ToHashSet();
                foreach (var t in p.Tasks.Where(x => x.Kind == LingoTaskKind.Translate))
                {
                    Assert.DoesNotContain(t.ToForeign ? t.Answer : t.Prompt, exampleSentences);
                    Assert.DoesNotContain(t.ToForeign ? t.Prompt : t.Answer, exampleSwedish);
                }
                var typed = p.Tasks.Where(t => t.Kind == LingoTaskKind.Translate).ToList();
                Assert.Equal(typed.Count, typed.Select(t => t.ToForeign ? t.Answer : t.Prompt).Distinct().Count());

                // the gap: one word is missing and it is among the choices; the pairing: four new sentences with four different translations
                var gapTask = p.Tasks.FirstOrDefault(t => t.Kind == LingoTaskKind.Gap);
                if (gapTask is not null)
                {
                    Assert.Equal(1, gapTask.Prompt.Split('\n')[1].Split(' ').Count(w => w == "_"));
                    Assert.Contains(gapTask.Answer, gapTask.Choices!);
                    Assert.InRange(gapTask.Choices!.Count, 3, 4);
                    Assert.Equal(gapTask.Choices.Count, gapTask.Choices.Distinct().Count());
                    var filled = gapTask.Prompt.Split('\n')[1].Replace("_", gapTask.Answer);
                    Assert.DoesNotContain(filled, exampleSentences);
                }
                var match = p.Tasks[5];
                Assert.Equal(4, match.Items!.Count);
                Assert.Equal(4, match.Choices!.Distinct().Count());
                Assert.Equal(new[] { 0, 1, 2, 3 }, match.Answer.Split(',').Select(int.Parse).OrderBy(i => i));
                Assert.All(match.Items, i => Assert.DoesNotContain(i, exampleSentences));
                Assert.All(match.Choices, c => Assert.DoesNotContain(c, exampleSwedish));

                // the dictionary: three or four holes, each with an answer that is accepted and nothing else is
                var dict = p.Tasks[6];
                Assert.InRange(dict.BlankIsSwedish.Count, 3, 4);
                Assert.Equal(dict.BlankIsSwedish.Count, dict.Answer.Split('|').Length);
                Assert.InRange(dict.Items!.Count, 8, 14);
                Assert.True(p.Check(6, dict.Answer), where);
                Assert.False(p.Check(6, string.Join('|', dict.Answer.Split('|').Select(_ => "xyz"))), where);
                Assert.False(p.Check(6, dict.Answer.Split('|')[0]), where);
                Assert.All(dict.Items.Where(l => !l.Contains('{')), l => Assert.Equal(2, l.Split('|').Length));

                // every word the tasks need has been seen in the examples
                var exampleText = string.Join(' ', p.Examples.Select(e => e.Foreign));
                var foreignSentences = p.Tasks.Where(t => t.Kind == LingoTaskKind.Translate).Select(t => t.ToForeign ? t.Answer : t.Prompt)
                    .Concat(p.Tasks.Where(t => t.Kind == LingoTaskKind.Gap).Select(t => t.Prompt.Split('\n')[1].Replace("_", t.Answer)))
                    .Concat(p.Tasks.Where(t => t.Kind == LingoTaskKind.Match).SelectMany(t => t.Items!));
                foreach (var sentence in foreignSentences)
                    foreach (var word in sentence.Split(' ').Where(x => x.Length > 2))
                    {
                        var root = p.Words.FirstOrDefault(w => word.Contains(w.Foreign));
                        Assert.True(root is not null, $"{where}: no known word in «{word}»");
                        Assert.Contains(root!.Foreign, exampleText);
                    }

                // the rules match the level: order + plural, then past, object, adjective, agreement
                Assert.Equal(new[] { 2, 4, 5, 7, 9, 11, 12, 13, 14, 15 }[level - 1], p.Rules.Count);
                Assert.Equal(3, p.Hints.Count);
                Assert.Equal((level >= 4 ? 13 : 10) + (level >= 8 ? 2 : 0), p.Words.Count);
            }
    }

    [Fact]
    public void The_correct_answer_is_accepted_and_a_wrong_one_is_not()
    {
        var p = LingoGenerator.For(Monday);
        for (var i = 0; i < p.Tasks.Count; i++)
        {
            Assert.True(p.Check(i, p.Tasks[i].Answer));
            Assert.False(p.Check(i, "kuplo"));
        }
    }

    [Fact]
    public void Answers_forgive_case_spacing_punctuation_and_swedish_articles()
    {
        var p = LingoGenerator.For(Monday);
        var toSwedish = Enumerable.Range(0, p.Tasks.Count).First(i => !p.Tasks[i].ToForeign);
        var swedish = p.Tasks[toSwedish].Answer;
        Assert.True(p.Check(toSwedish, "  " + swedish.ToUpperInvariant().Replace(".", "") + "   "));
        Assert.True(p.Check(toSwedish, swedish.Replace("En ", "").Replace("en ", "")));

        var toForeign = Enumerable.Range(0, p.Tasks.Count).First(i => p.Tasks[i].ToForeign);
        Assert.True(p.Check(toForeign, "  " + p.Tasks[toForeign].Answer.ToUpperInvariant() + " . "));
        Assert.False(p.Check(toForeign, ""));
        Assert.False(p.Check(toForeign, null));
        Assert.False(p.Check(99, "x"));
    }

    [Fact]
    public void Swedish_answers_may_leave_out_the_dots_on_a_a_o()
    {
        Assert.Equal(LingoPuzzle.Normalize("Katten såg en fågel.", swedish: true), LingoPuzzle.Normalize("katten sag fagel", swedish: true));
    }

    [Fact]
    public void Grammar_endings_never_hide_inside_ordinary_words()
    {
        // every language keeps four consonants for endings; none of them may occur in a vocabulary word
        for (var d = Monday; d < Monday.AddDays(100); d = d.AddDays(1))
        {
            var p = LingoGenerator.For(d, 5);
            var rootLetters = p.Words.SelectMany(w => w.Foreign).ToHashSet();
            var allLetters = p.Examples.SelectMany(e => e.Foreign).Where(char.IsLetter).ToHashSet();
            Assert.True(allLetters.Except(rootLetters).Count() >= 3, $"{d:yyyy-MM-dd}: endings should use their own letters");
        }
    }

    [Fact]
    public void An_article_that_changes_before_some_sounds_turns_up_on_hard_levels_and_is_never_asked_blind()
    {
        var found = 0;
        for (var d = Monday; d < Monday.AddDays(730); d = d.AddDays(1))
            foreach (var level in new[] { 6, 7, 8 })
            {
                var p = LingoGenerator.For(d, level);
                if (!p.Rules.Any(r => r.Contains("närmast ordet"))) continue;
                found++;
                // the examples must show the article both ways, otherwise the change could not be worked out
                var prefixes = p.Examples.SelectMany(e => e.Foreign.Split(' ')).Where(w => w.Contains('-')).Select(w => w[..w.IndexOf('-')]).Distinct().ToList();
                Assert.True(prefixes.Count >= 2, $"{d} level {level}: article shown only as {string.Join(",", prefixes)}");
            }
        Assert.True(found > 20, $"only {found} puzzles used it");
    }
}
