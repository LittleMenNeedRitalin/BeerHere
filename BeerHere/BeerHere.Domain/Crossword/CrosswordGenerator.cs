using BeerHere.Domain.Lingo;

namespace BeerHere.Domain.Crossword;

/// <summary>
/// Makes the day's mini crossword. The grid is a lattice: three five-letter words across (rows 1, 3 and 5) and three down (columns 1, 3 and 5)
/// that cross in nine squares, with black squares in between. The same date always gives the same puzzle.
/// </summary>
public static class CrosswordGenerator
{
    private static readonly int[] Lines = [0, 2, 4];

    public static CrosswordPuzzle For(DateOnly date)
    {
        for (var salt = 0; salt < 20; salt++)
            if (TryBuild(date, salt) is { } puzzle) return puzzle;
        throw new InvalidOperationException($"Could not build a crossword for {date:yyyy-MM-dd}.");
    }

    private static CrosswordPuzzle? TryBuild(DateOnly date, int salt)
    {
        var rng = new LingoGenerator.Rng((ulong)(date.DayNumber + 1) * 0x9E3779B97F4A7C15UL + (ulong)salt * 0x632BE59BD9B4E019UL);
        var words = rng.Shuffled(Enumerable.Range(0, CrosswordWords.All.Length)).ToList();
        var w = CrosswordWords.All;

        // which words have these letters in places 1, 3 and 5, and which pairs of first and third letters exist at all
        var byTriple = new Dictionary<(char, char, char), List<int>>();
        var pairs = new HashSet<(char, char)>();
        foreach (var i in words)
        {
            var s = w[i].Word;
            (byTriple.TryGetValue((s[0], s[2], s[4]), out var list) ? list : byTriple[(s[0], s[2], s[4])] = []).Add(i);
            pairs.Add((s[0], s[2]));
        }

        foreach (var a in words)
            foreach (var b in words)
            {
                if (a == b || !Lines.All(c => pairs.Contains((w[a].Word[c], w[b].Word[c])))) continue;
                foreach (var c3 in words)
                {
                    if (c3 == a || c3 == b) continue;
                    var chosen = new List<int> { a, b, c3 };
                    var down = new List<int>();
                    foreach (var col in Lines)
                    {
                        var key = (w[a].Word[col], w[b].Word[col], w[c3].Word[col]);
                        var pick = byTriple.TryGetValue(key, out var options) ? options.FirstOrDefault(o => !chosen.Contains(o) && !down.Contains(o)) : -1;
                        if (!byTriple.ContainsKey(key) || (options!.All(o => chosen.Contains(o) || down.Contains(o)))) { down.Clear(); break; }
                        down.Add(pick);
                    }
                    if (down.Count == 3) return rng.Chance(50) ? Build(date, down, [a, b, c3]) : Build(date, [a, b, c3], down);
                }
            }
        return null;
    }

    private static CrosswordPuzzle Build(DateOnly date, List<int> across, List<int> down)
    {
        var w = CrosswordWords.All;
        var grid = new char[5, 5];
        for (var r = 0; r < 5; r++) for (var c = 0; c < 5; c++) grid[r, c] = '#';
        for (var i = 0; i < 3; i++)
            for (var k = 0; k < 5; k++)
            {
                grid[Lines[i], k] = w[across[i]].Word[k];
                grid[k, Lines[i]] = w[down[i]].Word[k];
            }

        // numbers go on squares where a word starts, counted left to right, top to bottom
        var entries = new List<CrossEntry>();
        var number = 0;
        for (var r = 0; r < 5; r++)
            for (var c = 0; c < 5; c++)
            {
                if (grid[r, c] == '#') continue;
                var startsAcross = (c == 0 || grid[r, c - 1] == '#') && c < 4 && grid[r, c + 1] != '#';
                var startsDown = (r == 0 || grid[r - 1, c] == '#') && r < 4 && grid[r + 1, c] != '#';
                if (!startsAcross && !startsDown) continue;
                number++;
                if (startsAcross) { var e = w[across[Array.IndexOf(Lines, r)]]; entries.Add(new CrossEntry(number, CrossDirection.Across, r, c, e.Word, e.Clue)); }
                if (startsDown) { var e = w[down[Array.IndexOf(Lines, c)]]; entries.Add(new CrossEntry(number, CrossDirection.Down, r, c, e.Word, e.Clue)); }
            }
        var rows = Enumerable.Range(0, 5).Select(r => new string(Enumerable.Range(0, 5).Select(c => grid[r, c]).ToArray())).ToList();
        return new CrosswordPuzzle(date, rows, entries);
    }
}
