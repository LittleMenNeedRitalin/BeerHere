using BeerHere.Domain.Crossword;
using Xunit;

namespace BeerHere.Domain.Tests;

public class CrosswordTests
{
    private static readonly DateOnly Start = new(2026, 12, 14);

    [Fact]
    public void The_same_date_always_gives_the_same_crossword()
    {
        var a = CrosswordGenerator.For(Start);
        var b = CrosswordGenerator.For(Start);
        Assert.Equal(a.Grid, b.Grid);
        Assert.Equal(a.Entries, b.Entries);
    }

    [Fact]
    public void Every_day_of_two_years_gives_a_valid_crossword()
    {
        for (var d = Start; d < Start.AddDays(730); d = d.AddDays(1))
        {
            var p = CrosswordGenerator.For(d);
            var where = $"{d:yyyy-MM-dd}";
            Assert.Equal(5, p.Size);
            Assert.Equal(6, p.Entries.Count);
            Assert.Equal(6, p.Entries.Select(e => e.Answer).Distinct().Count());
            Assert.Equal(3, p.Entries.Count(e => e.Direction == CrossDirection.Across));
            foreach (var e in p.Entries)
            {
                Assert.Equal(5, e.Answer.Length);
                Assert.False(string.IsNullOrWhiteSpace(e.Clue), where);
                var read = new string(e.Cells().Select(x => p.Solution(x.Row, x.Col)).ToArray());
                Assert.True(read == e.Answer, $"{where}: grid says {read} but the entry says {e.Answer}");
            }
            // the grid has exactly the squares the six words cover, 21 of them, and the rest are black
            Assert.Equal(21, Enumerable.Range(0, 5).SelectMany(r => Enumerable.Range(0, 5).Select(c => (r, c))).Count(x => !p.IsBlack(x.r, x.c)));
            Assert.True(p.IsSolved(p.Grid));
        }
    }

    [Fact]
    public void Numbers_follow_reading_order_and_share_squares_that_start_two_words()
    {
        var p = CrosswordGenerator.For(Start);
        Assert.Equal(1, p.NumberAt(0, 0));
        Assert.Equal(p.Entries.Select(e => e.Number).Distinct().Order().ToList(), Enumerable.Range(1, p.Entries.Select(e => e.Number).Max()).ToList());
        Assert.Equal(CrossDirection.Across, p.EntryAt(0, 0, CrossDirection.Across)!.Direction);
        Assert.Null(p.EntryAt(1, 1, CrossDirection.Across));
    }

    [Fact]
    public void A_crossword_is_solved_only_when_every_square_is_right()
    {
        var p = CrosswordGenerator.For(Start);
        var lower = p.Grid.Select(r => r.ToLowerInvariant().Replace('#', ' ')).ToList();
        Assert.True(p.IsSolved(lower));
        var wrong = p.Grid.Select(r => r.Replace('#', ' ')).ToList();
        wrong[0] = "ZZZZZ";
        Assert.False(p.IsSolved(wrong));
        Assert.False(p.IsSolved(Enumerable.Repeat("", 5).ToList()));
    }

    [Fact]
    public void The_word_list_is_clean()
    {
        var all = (IEnumerable<(string Word, string Clue)>)typeof(CrosswordGenerator).Assembly.GetType("BeerHere.Domain.Crossword.CrosswordWords")!
            .GetProperty("All")!.GetValue(null)!;
        var words = all.ToList();
        foreach (var (word, clue) in words)
        {
            Assert.True(word.Length == 5, $"{word} is not five letters");
            Assert.True(word.All(char.IsLetter) && word == word.ToUpperInvariant(), $"{word} should be five capital letters");
            Assert.False(string.IsNullOrWhiteSpace(clue), $"{word} has no clue");
            Assert.False(clue.Contains(word, StringComparison.OrdinalIgnoreCase), $"the clue for {word} gives it away");
        }
        Assert.Equal(words.Count, words.Select(w => w.Word).Distinct().Count());
    }

    [Fact]
    public void Crosswords_do_not_repeat_for_a_long_time()
    {
        var grids = new HashSet<string>();
        for (var d = Start; d < Start.AddDays(365); d = d.AddDays(1)) grids.Add(string.Join("", CrosswordGenerator.For(d).Grid));
        Assert.True(grids.Count >= 200, $"only {grids.Count} different crosswords in a year");
    }
}
