namespace BeerHere.Domain.Chess;

/// <summary>What each side has left on the board, and so who is ahead by how much. Worked out from the position, so nothing has to be stored.</summary>
public sealed record ChessMaterial(IReadOnlyDictionary<char, int> White, IReadOnlyDictionary<char, int> Black)
{
    /// <summary>The usual values: pawn 1, knight and bishop 3, rook 5, queen 9.</summary>
    public static int ValueOf(char piece) => char.ToLowerInvariant(piece) switch { 'p' => 1, 'n' => 3, 'b' => 3, 'r' => 5, 'q' => 9, _ => 0 };

    private static readonly (char Piece, int Start)[] Army = [('p', 8), ('n', 2), ('b', 2), ('r', 2), ('q', 1)];

    /// <summary>The material in the first field of a FEN (the placement of the pieces).</summary>
    public static ChessMaterial FromFen(string fen)
    {
        var white = Army.ToDictionary(a => a.Piece, _ => 0);
        var black = Army.ToDictionary(a => a.Piece, _ => 0);
        foreach (var c in fen.Split(' ')[0])
        {
            if (!char.IsLetter(c) || char.ToLowerInvariant(c) == 'k') continue;
            (char.IsUpper(c) ? white : black)[char.ToLowerInvariant(c)]++;
        }
        return new ChessMaterial(white, black);
    }

    public int WhitePoints => White.Sum(x => ValueOf(x.Key) * x.Value);
    public int BlackPoints => Black.Sum(x => ValueOf(x.Key) * x.Value);

    /// <summary>Points ahead for white (negative when black is ahead).</summary>
    public int WhiteLead => WhitePoints - BlackPoints;

    /// <summary>How many points ahead the given side is, so a side that is behind gets a negative number.</summary>
    public int Lead(bool white) => white ? WhiteLead : -WhiteLead;

    /// <summary>
    /// The pieces the given side has taken from the other side, biggest first, such as "q", "r", "p", "p". A promotion makes a side have more
    /// pieces than it started with, so nothing is counted as taken twice.
    /// </summary>
    public IReadOnlyList<char> TakenBy(bool white)
    {
        var theirs = white ? Black : White;
        return Army.Reverse().SelectMany(a => Enumerable.Repeat(a.Piece, Math.Max(0, a.Start - theirs[a.Piece]))).ToList();
    }
}
