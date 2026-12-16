namespace BeerHere.Domain.Crossword;

public enum CrossDirection { Across, Down }

/// <summary>One word of the crossword: where it starts, its number, the answer and the clue.</summary>
public sealed record CrossEntry(int Number, CrossDirection Direction, int Row, int Col, string Answer, string Clue)
{
    public IEnumerable<(int Row, int Col)> Cells() =>
        Enumerable.Range(0, Answer.Length).Select(i => Direction == CrossDirection.Across ? (Row, Col + i) : (Row + i, Col));
}

/// <summary>
/// The day's mini crossword, in the spirit of The New York Times Mini: a small grid with black squares, a number on every square where a word
/// starts, clues across and down, and the same puzzle for everybody on the same date. <see cref="Grid"/> holds the solution row by row, with
/// '#' for a black square.
/// </summary>
public sealed record CrosswordPuzzle(DateOnly Date, IReadOnlyList<string> Grid, IReadOnlyList<CrossEntry> Entries)
{
    public int Size => Grid.Count;
    public bool IsBlack(int row, int col) => Grid[row][col] == '#';
    public char Solution(int row, int col) => Grid[row][col];

    /// <summary>The clue number printed in a square, if a word starts there.</summary>
    public int? NumberAt(int row, int col) => Entries.Where(e => e.Row == row && e.Col == col).Select(e => (int?)e.Number).FirstOrDefault();

    /// <summary>The entry of the given direction that covers a square.</summary>
    public CrossEntry? EntryAt(int row, int col, CrossDirection direction) =>
        Entries.FirstOrDefault(e => e.Direction == direction && e.Cells().Contains((row, col)));

    /// <summary>Is every square filled in with the right letter? Case does not matter.</summary>
    public bool IsSolved(IReadOnlyList<string> letters)
    {
        for (var r = 0; r < Size; r++)
            for (var c = 0; c < Size; c++)
                if (!IsBlack(r, c) && !(letters[r].Length > c && char.ToUpperInvariant(letters[r][c]) == Solution(r, c))) return false;
        return true;
    }
}
