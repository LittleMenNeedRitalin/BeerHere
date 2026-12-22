namespace BeerHere.Domain.Wordfeud;

public enum WordfeudBonus { None, DoubleLetter, TripleLetter, DoubleWord, TripleWord }

/// <summary>The board (15 by 15), the tiles and what they are worth.</summary>
public static class WordfeudBoard
{
    public const int Size = 15;
    public const int Center = 7;
    public const int RackSize = 7;
    public const int BingoBonus = 40;

    // One corner (8 by 8) of the board; the other three are mirrors of it. d/t = double/triple letter, D/T = double/triple word.
    private static readonly string[] Corner =
    [
        "T...D..d",
        ".d...t..",
        "..D...d.",
        "...t..D.",
        "D...t...",
        ".t...t..",
        "..d...d.",
        "d.......",
    ];

    public static WordfeudBonus BonusAt(int row, int col)
    {
        var r = Math.Min(row, Size - 1 - row);
        var c = Math.Min(col, Size - 1 - col);
        return Corner[r][c] switch
        {
            'd' => WordfeudBonus.DoubleLetter,
            't' => WordfeudBonus.TripleLetter,
            'D' => WordfeudBonus.DoubleWord,
            'T' => WordfeudBonus.TripleWord,
            _ => WordfeudBonus.None,
        };
    }

    /// <summary>The tiles in the bag at the start: letter, how many, and what it is worth. The two blanks are written '?' and are worth nothing.</summary>
    public static readonly (char Letter, int Count, int Points)[] Tiles =
    [
        ('a', 8, 1), ('b', 2, 3), ('c', 1, 8), ('d', 5, 1), ('e', 7, 1), ('f', 2, 3), ('g', 3, 2), ('h', 2, 3), ('i', 5, 1), ('j', 1, 7),
        ('k', 3, 3), ('l', 5, 1), ('m', 3, 3), ('n', 6, 1), ('o', 5, 2), ('p', 2, 4), ('r', 8, 1), ('s', 8, 1), ('t', 8, 1), ('u', 3, 3),
        ('v', 2, 4), ('x', 1, 8), ('y', 1, 7), ('z', 1, 10), ('å', 2, 4), ('ä', 2, 4), ('ö', 2, 4), ('?', 2, 0),
    ];

    public static int Points(char tile)
    {
        var lower = char.ToLowerInvariant(tile);
        foreach (var t in Tiles) if (t.Letter == lower) return t.Points;
        return 0;
    }

    public static bool IsLetter(char c) => (c is >= 'a' and <= 'z') || c is 'å' or 'ä' or 'ö';

    public static string FullBag()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (letter, count, _) in Tiles) sb.Append(letter, count);
        return sb.ToString();
    }
}
