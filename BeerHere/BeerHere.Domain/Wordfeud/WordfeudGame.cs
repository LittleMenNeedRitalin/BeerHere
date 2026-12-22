using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Wordfeud;

/// <summary>One tile put on the board: where, which letter, and whether it is a blank standing for that letter.</summary>
public sealed record WordfeudPlacement(int Row, int Col, char Letter, bool Blank);

public enum WordfeudMoveKind { Play, Pass, Swap, Resign }

/// <summary>A word a move made, and what it scored.</summary>
public sealed record WordfeudWordScore(string Word, int Points);

/// <summary>What a move would be worth (or was worth): the words and the total, bingo bonus included.</summary>
public sealed record WordfeudPlay(IReadOnlyList<WordfeudWordScore> Words, int Score, bool Bingo);

public sealed class WordfeudMove
{
    public int Seat { get; set; }
    public WordfeudMoveKind Kind { get; set; }
    public int Score { get; set; }
    public List<string> Words { get; set; } = [];
    public int Tiles { get; set; }
}

/// <summary>
/// A game of Wordfeud between two people: a 15 by 15 board, seven tiles each, words that cross and score on bonus squares.
/// The whole game is plain data (kept as JSON) and every rule is checked here, so the pages only show it and pass moves on.
/// </summary>
public sealed class WordfeudGame
{
    public List<string> Players { get; set; } = [];
    /// <summary>225 characters, row by row: '.' is empty, a lower-case letter is a tile, an upper-case letter is a blank standing for that letter.</summary>
    public string Cells { get; set; } = new('.', WordfeudBoard.Size * WordfeudBoard.Size);
    public List<string> Racks { get; set; } = ["", ""];
    public string Bag { get; set; } = "";
    public List<int> Scores { get; set; } = [0, 0];
    public int Turn { get; set; }
    public int Passes { get; set; }
    public bool Finished { get; set; }
    /// <summary>The winning seat, or null when it ended even (or is still going).</summary>
    public int? Winner { get; set; }
    public string? EndReason { get; set; }
    public List<WordfeudMove> History { get; set; } = [];
    /// <summary>The squares (row * 15 + column) the latest word was laid on, so they can be marked.</summary>
    public List<int> LastPlaced { get; set; } = [];

    public int SeatOf(Guid user) => Players.IndexOf(user.ToString());
    public bool BoardIsEmpty => Cells.All(c => c == '.');

    public static WordfeudGame Start(Guid first, Guid second, Random random)
    {
        var bag = WordfeudBoard.FullBag().OrderBy(_ => random.Next()).ToArray();
        var game = new WordfeudGame { Players = [first.ToString(), second.ToString()], Turn = random.Next(2) };
        var racks = new[] { new string(bag[..WordfeudBoard.RackSize]), new string(bag[WordfeudBoard.RackSize..(2 * WordfeudBoard.RackSize)]) };
        game.Racks = [racks[0], racks[1]];
        game.Bag = new string(bag[(2 * WordfeudBoard.RackSize)..]);
        return game;
    }

    public char At(int row, int col) => Cells[row * WordfeudBoard.Size + col];

    private static bool InBounds(int row, int col) => row is >= 0 and < WordfeudBoard.Size && col is >= 0 and < WordfeudBoard.Size;

    private void RequireTurn(int seat)
    {
        if (Finished) throw new DomainException("Partiet är slut.");
        if (seat is < 0 or > 1) throw new DomainException("Du är inte med i det här partiet.");
        if (seat != Turn) throw new DomainException("Det är inte din tur.");
    }

    // ---- Playing a word ----

    /// <summary>Checks a move and says what it would score. Throws a DomainException saying what is wrong with it.</summary>
    public WordfeudPlay Evaluate(int seat, IReadOnlyList<WordfeudPlacement> placements, IWordList words)
    {
        RequireTurn(seat);
        return Check(seat, placements, words);
    }

    private WordfeudPlay Check(int seat, IReadOnlyList<WordfeudPlacement> placements, IWordList dictionary)
    {
        if (placements.Count == 0) throw new DomainException("Lägg minst en bricka.");
        if (placements.Count > WordfeudBoard.RackSize) throw new DomainException("Du har bara sju brickor.");
        if (placements.Any(p => !InBounds(p.Row, p.Col))) throw new DomainException("Brickan ligger utanför brädet.");
        if (placements.Any(p => !WordfeudBoard.IsLetter(p.Letter))) throw new DomainException("Det där är ingen bokstav.");
        if (placements.Select(p => (p.Row, p.Col)).Distinct().Count() != placements.Count) throw new DomainException("Två brickor ligger på samma ruta.");
        if (placements.Any(p => At(p.Row, p.Col) != '.')) throw new DomainException("Rutan är redan upptagen.");

        // the tiles have to come from the rack (a blank is used for a letter that is not there)
        var rack = Racks[seat].ToList();
        foreach (var p in placements)
        {
            var tile = p.Blank ? '?' : p.Letter;
            if (!rack.Remove(tile)) throw new DomainException(p.Blank ? "Du har ingen blank bricka." : $"Du har ingen {char.ToUpperInvariant(p.Letter)}.");
        }

        var sameRow = placements.Select(p => p.Row).Distinct().Count() == 1;
        var sameCol = placements.Select(p => p.Col).Distinct().Count() == 1;
        if (!sameRow && !sameCol) throw new DomainException("Brickorna måste ligga på en rad, i en och samma riktning.");

        var board = Cells.ToCharArray();
        foreach (var p in placements) board[p.Row * WordfeudBoard.Size + p.Col] = p.Blank ? char.ToUpperInvariant(p.Letter) : p.Letter;
        char Get(int r, int c) => board[r * WordfeudBoard.Size + c];
        var isNew = placements.ToDictionary(p => (p.Row, p.Col));

        // no gaps between the first and the last tile of the move
        if (placements.Count > 1)
        {
            if (sameRow)
            {
                var r = placements[0].Row;
                for (var c = placements.Min(p => p.Col); c <= placements.Max(p => p.Col); c++) if (Get(r, c) == '.') throw new DomainException("Det får inte vara luckor mellan brickorna.");
            }
            else
            {
                var c = placements[0].Col;
                for (var r = placements.Min(p => p.Row); r <= placements.Max(p => p.Row); r++) if (Get(r, c) == '.') throw new DomainException("Det får inte vara luckor mellan brickorna.");
            }
        }

        // every run of two or more letters the new tiles are part of is a word
        var runs = new List<(int Row, int Col, bool Horizontal, int Length)>();
        void AddRun(int row, int col, bool horizontal)
        {
            int dr = horizontal ? 0 : 1, dc = horizontal ? 1 : 0;
            var (r, c) = (row, col);
            while (InBounds(r - dr, c - dc) && Get(r - dr, c - dc) != '.') { r -= dr; c -= dc; }
            var (sr, sc) = (r, c);
            var len = 0;
            while (InBounds(r, c) && Get(r, c) != '.') { len++; r += dr; c += dc; }
            if (len >= 2 && !runs.Contains((sr, sc, horizontal, len))) runs.Add((sr, sc, horizontal, len));
        }
        foreach (var p in placements) { AddRun(p.Row, p.Col, true); AddRun(p.Row, p.Col, false); }
        if (runs.Count == 0) throw new DomainException("Ett ord måste vara minst två bokstäver.");

        if (BoardIsEmpty)
        {
            if (!placements.Any(p => p.Row == WordfeudBoard.Center && p.Col == WordfeudBoard.Center)) throw new DomainException("Första ordet ska ligga över stjärnan i mitten.");
            if (placements.Count < 2) throw new DomainException("Första ordet måste vara minst två bokstäver.");
        }
        else
        {
            var touches = runs.Any(run => Cells_Of(run).Any(cell => !isNew.ContainsKey(cell)));
            if (!touches) throw new DomainException("Ordet måste hänga ihop med brickorna som redan ligger där.");
        }

        IEnumerable<(int Row, int Col)> Cells_Of((int Row, int Col, bool Horizontal, int Length) run) =>
            Enumerable.Range(0, run.Length).Select(i => run.Horizontal ? (run.Row, run.Col + i) : (run.Row + i, run.Col));

        // all the words are checked, and scored with the bonus squares the new tiles stand on
        var scored = new List<WordfeudWordScore>();
        foreach (var run in runs)
        {
            var text = new string(Cells_Of(run).Select(cell => char.ToLowerInvariant(Get(cell.Row, cell.Col))).ToArray());
            if (!dictionary.Contains(text)) throw new DomainException($"«{text}» finns inte i ordlistan.");
            int sum = 0, multiplier = 1;
            foreach (var cell in Cells_Of(run))
            {
                var ch = Get(cell.Row, cell.Col);
                var value = char.IsUpper(ch) ? 0 : WordfeudBoard.Points(ch);
                if (isNew.ContainsKey(cell))
                {
                    switch (WordfeudBoard.BonusAt(cell.Row, cell.Col))
                    {
                        case WordfeudBonus.DoubleLetter: value *= 2; break;
                        case WordfeudBonus.TripleLetter: value *= 3; break;
                        case WordfeudBonus.DoubleWord: multiplier *= 2; break;
                        case WordfeudBonus.TripleWord: multiplier *= 3; break;
                    }
                }
                sum += value;
            }
            scored.Add(new WordfeudWordScore(text, sum * multiplier));
        }
        var bingo = placements.Count == WordfeudBoard.RackSize;
        return new WordfeudPlay(scored, scored.Sum(w => w.Points) + (bingo ? WordfeudBoard.BingoBonus : 0), bingo);
    }

    public WordfeudPlay Play(int seat, IReadOnlyList<WordfeudPlacement> placements, IWordList words)
    {
        RequireTurn(seat);
        var play = Check(seat, placements, words);

        var cells = Cells.ToCharArray();
        var rack = Racks[seat].ToList();
        foreach (var p in placements)
        {
            cells[p.Row * WordfeudBoard.Size + p.Col] = p.Blank ? char.ToUpperInvariant(p.Letter) : p.Letter;
            rack.Remove(p.Blank ? '?' : p.Letter);
        }
        Cells = new string(cells);
        var draw = Math.Min(Bag.Length, WordfeudBoard.RackSize - rack.Count);
        rack.AddRange(Bag[..draw]);
        Bag = Bag[draw..];
        Racks[seat] = new string(rack.ToArray());
        Scores[seat] += play.Score;
        Passes = 0;
        LastPlaced = placements.Select(p => p.Row * WordfeudBoard.Size + p.Col).ToList();
        History.Add(new WordfeudMove { Seat = seat, Kind = WordfeudMoveKind.Play, Score = play.Score, Words = play.Words.Select(w => w.Word).ToList(), Tiles = placements.Count });

        if (Racks[seat].Length == 0 && Bag.Length == 0)
        {
            // the one who is out of tiles gets what the other has left, and the other loses it
            var other = 1 - seat;
            var left = Racks[other].Sum(WordfeudBoard.Points);
            Scores[seat] += left;
            Scores[other] -= left;
            Finish("Alla brickor är slut.");
        }
        else Turn = 1 - seat;
        return play;
    }

    // ---- The other moves ----

    public void Pass(int seat)
    {
        RequireTurn(seat);
        History.Add(new WordfeudMove { Seat = seat, Kind = WordfeudMoveKind.Pass });
        Passes++;
        if (Passes >= 2)
        {
            for (var s = 0; s < 2; s++) Scores[s] -= Racks[s].Sum(WordfeudBoard.Points);
            Finish("Båda passade.");
        }
        else Turn = 1 - seat;
    }

    /// <summary>Puts the letters back in the bag and draws new ones. Needs at least seven tiles left in the bag.</summary>
    public void Swap(int seat, string letters)
    {
        RequireTurn(seat);
        if (string.IsNullOrEmpty(letters)) throw new DomainException("Välj brickorna du vill byta.");
        if (Bag.Length < WordfeudBoard.RackSize) throw new DomainException("Det är för få brickor kvar i påsen för att byta.");
        var rack = Racks[seat].ToList();
        foreach (var ch in letters) if (!rack.Remove(ch)) throw new DomainException("Du har inte de brickorna.");
        var draw = Bag[..letters.Length];
        var bag = Bag[letters.Length..] + letters;
        rack.AddRange(draw);
        Racks[seat] = new string(rack.ToArray());
        Bag = new string(bag.OrderBy(_ => Random.Shared.Next()).ToArray());
        History.Add(new WordfeudMove { Seat = seat, Kind = WordfeudMoveKind.Swap, Tiles = letters.Length });
        Passes = 0;
        Turn = 1 - seat;
    }

    /// <summary>Gives up (it does not have to be your turn). The other person wins.</summary>
    public void Resign(int seat)
    {
        if (Finished) throw new DomainException("Partiet är slut.");
        if (seat is < 0 or > 1) throw new DomainException("Du är inte med i det här partiet.");
        History.Add(new WordfeudMove { Seat = seat, Kind = WordfeudMoveKind.Resign });
        Finished = true;
        Winner = 1 - seat;
        EndReason = "Gav upp.";
    }

    private void Finish(string reason)
    {
        Finished = true;
        EndReason = reason;
        Winner = Scores[0] == Scores[1] ? null : Scores[0] > Scores[1] ? 0 : 1;
    }

    /// <summary>Shuffles a rack for its owner (just the order; nothing else changes).</summary>
    public void ShuffleRack(int seat)
    {
        if (seat is < 0 or > 1) throw new DomainException("Du är inte med i det här partiet.");
        Racks[seat] = new string(Racks[seat].OrderBy(_ => Random.Shared.Next()).ToArray());
    }
}
