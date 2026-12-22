using BeerHere.Domain.Lingo;
using Xunit;

namespace BeerHere.Domain.Tests;

/// <summary>
/// Checks the number puzzles with a reader that knows nothing about the generator: it only takes the word list of the puzzle
/// (what each word means) and adds the words up. Every example and every task must come out as the number it says.
/// </summary>
public class LingoNumbersMathTests
{
    private static int Group(List<string> p, Dictionary<string, int> val, bool vigesimal, int baseValue, bool hasJoiner)
    {
        if (vigesimal)
        {
            var twenty = p.FindIndex(w => val[w] == 20);
            if (twenty < 0) return p.Sum(w => val[w]);
            var others = p.Where((w, i) => i != twenty).ToList();
            return (others.Count == 0 ? 1 : others.Sum(w => val[w])) * 20;
        }
        var b = p.FindIndex(w => val[w] == baseValue);
        if (b < 0) return p.Sum(w => val[w]);
        var left = p.Take(b).ToList();
        var right = p.Skip(b + 1).ToList();
        if (hasJoiner) return (left.Count + right.Count == 0 ? 1 : left.Concat(right).Sum(w => val[w])) * baseValue;
        return (left.Count == 0 ? 1 : left.Sum(w => val[w])) * baseValue + right.Sum(w => val[w]);
    }

    private static int Read(List<string> words, Dictionary<string, int> val, string joiner, string? minus, bool vigesimal, int baseValue)
    {
        var hasJoiner = joiner != "";
        if (!vigesimal && minus is not null && words.Contains(minus))
        {
            var i = words.IndexOf(minus);
            return Read(words.Take(i).ToList(), val, joiner, minus, vigesimal, baseValue) - val[words[i + 1]];
        }
        var parts = new List<List<string>> { new() };
        foreach (var w in words) { if (w == joiner) parts.Add([]); else parts[^1].Add(w); }
        var total = 0;
        foreach (var p in parts)
        {
            if (vigesimal && minus is not null && p.Contains(minus))
            {
                var i = p.IndexOf(minus);
                total += Group(p.Take(i).ToList(), val, vigesimal, baseValue, hasJoiner) - val[p[i + 1]];
            }
            else total += Group(p, val, vigesimal, baseValue, hasJoiner);
        }
        return total;
    }

    [Fact]
    public void Every_number_in_every_number_puzzle_adds_up_by_the_words_meaning()
    {
        var bad = new List<string>();
        var start = new DateOnly(2026, 12, 14);
        for (var level = 1; level <= LingoGenerator.Levels; level++)
            for (var d = start; d < start.AddDays(365); d = d.AddDays(1))
            {
                var p = LingoGenerator.For(d, level, LingoKind.Numbers);
                if (p.IsMath) continue;   // the sums have their own test below
                var val = new Dictionary<string, int>();
                string joiner = "", minus = "";
                foreach (var w in p.Words)
                {
                    if (w.Swedish == "och") joiner = w.Foreign;
                    else if (w.Swedish == "minus") minus = w.Foreign;
                    else val[w.Foreign] = int.Parse(w.Swedish);
                }

                void Check(string words, int expected, string what)
                {
                    var list = words.Split(' ').ToList();
                    if (list.Any(w => w != joiner && w != minus && !val.ContainsKey(w))) { bad.Add($"{d} level {level} {what}: unknown word in «{words}»"); return; }
                    var got = Read(list, val, joiner, minus == "" ? null : minus, level >= 6, val.Values.Max());
                    if (got != expected) bad.Add($"{d} level {level} {what}: «{words}» is {got}, not {expected}");
                }
                foreach (var e in p.Examples) Check(e.Foreign, int.Parse(e.Swedish), "example");
                foreach (var t in p.Tasks.Where(x => x.Kind == LingoTaskKind.Translate)) Check(t.ToForeign ? t.Answer : t.Prompt, int.Parse(t.ToForeign ? t.Prompt : t.Answer), "task");
                foreach (var t in p.Tasks.Where(x => x.Kind == LingoTaskKind.Match))
                    foreach (var pair in t.Answer.Split(',').Select((n, i) => (Words: t.Items![i], Figure: t.Choices![int.Parse(n)]))) Check(pair.Words, int.Parse(pair.Figure), "pairing");
            }
        Assert.True(bad.Count == 0, $"{bad.Count} wrong. First: " + string.Join(" | ", bad.Take(5)));
    }

    [Fact]
    public void The_sums_of_the_hard_level_are_true_have_no_swedish_or_digits_and_only_use_words_the_examples_showed()
    {
        var bad = new List<string>();
        var sums = 0;
        var start = new DateOnly(2026, 12, 14);
        for (var d = start; d < start.AddDays(2 * 365); d = d.AddDays(1))
        {
            var p = LingoGenerator.For(d, 8, LingoKind.Numbers);
            if (!p.IsMath) continue;
            sums++;
            var val = new Dictionary<string, int>();
            var joiner = "";
            foreach (var w in p.Words) { if (w.Swedish == "och") joiner = w.Foreign; else val[w.Foreign] = int.Parse(w.Swedish); }
            var b = val.Values.Max();

            int Number(string words) => Read(words.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(), val, joiner, null, false, b);
            bool True(string left, char op, string right, string result) => (op == '+' ? Number(left) + Number(right) : Number(left) * Number(right)) == Number(result);
            void Equation(string text, string? fill, string what)
            {
                if (fill is not null) text = text.Replace("?", fill);
                var m = System.Text.RegularExpressions.Regex.Match(text, @"^(.+?) ([+•]) (.+?) = (.+)$");
                if (!m.Success || !True(m.Groups[1].Value, m.Groups[2].Value[0], m.Groups[3].Value, m.Groups[4].Value)) bad.Add($"{d} {what}: «{text}» is not a true sum");
                if (text.Any(char.IsDigit)) bad.Add($"{d} {what}: a digit in «{text}»");
            }
            foreach (var e in p.Examples) { Equation(e.Foreign, null, "example"); if (e.Swedish != "") bad.Add($"{d}: Swedish in an example"); }
            var shown = p.Examples.SelectMany(e => e.Foreign.Split(' ')).ToHashSet();
            foreach (var t in p.Tasks)
            {
                if (!t.ToForeign) bad.Add($"{d}: a task that asks for Swedish");
                Equation(t.Prompt, t.Answer, "task");
                if (t.Prompt.Split(' ').Concat(t.Answer.Split(' ')).Any(w => w is not ("+" or "•" or "=" or "?") && !shown.Contains(w))) bad.Add($"{d}: a task uses a word no example showed");
            }
        }
        Assert.True(sums > 300, "there should be many sum days");
        Assert.True(bad.Count == 0, $"{bad.Count} wrong. First: " + string.Join(" | ", bad.Take(5)));
    }

    [Fact]
    public void The_rules_name_the_made_up_words_and_never_the_swedish_ones()
    {
        var start = new DateOnly(2026, 12, 14);
        for (var level = 1; level <= LingoGenerator.Levels; level++)
            for (var d = start; d < start.AddDays(60); d = d.AddDays(1))
            {
                var p = LingoGenerator.For(d, level, LingoKind.Numbers);
                foreach (var rule in p.Rules)
                    foreach (var quoted in System.Text.RegularExpressions.Regex.Matches(rule, "«([^»]*)»").Select(m => m.Groups[1].Value).Where(q => q is not ("och" or "minus")))
                        Assert.True(p.Words.Any(w => w.Foreign == quoted), $"{d} level {level}: «{quoted}» in the rules is not a word of the language");
            }
    }
}
