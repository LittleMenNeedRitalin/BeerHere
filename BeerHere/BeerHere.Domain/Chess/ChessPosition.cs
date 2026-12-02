using System.Text;

namespace BeerHere.Domain.Chess;

/// <summary>Piece kinds. On the board white pieces are positive and black pieces negative.</summary>
public static class Piece
{
    public const int Pawn = 1, Knight = 2, Bishop = 3, Rook = 4, Queen = 5, King = 6;
}

/// <summary>A move between two squares (0 = a1, 7 = h1, 63 = h8). Promotion is a piece kind (2-5) or 0.</summary>
public readonly record struct Move(int From, int To, int Promotion = 0)
{
    public static string SquareName(int sq) => $"{(char)('a' + sq % 8)}{sq / 8 + 1}";
    public static int ParseSquare(string s) => (s[0] - 'a') + (s[1] - '1') * 8;

    /// <summary>The move as text, for example "e2e4" or "e7e8q".</summary>
    public string Uci => SquareName(From) + SquareName(To) + Promotion switch
    {
        Piece.Knight => "n", Piece.Bishop => "b", Piece.Rook => "r", Piece.Queen => "q", _ => "",
    };
}

public enum Outcome { Ongoing, Checkmate, Stalemate, InsufficientMaterial, FiftyMoves }

/// <summary>
/// A chess position with the complete rules: legal moves, check, checkmate, stalemate, castling, en passant, promotion.
/// Immutable: playing a move gives a new position.
/// </summary>
public sealed class ChessPosition
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private const int WhiteKingSide = 1, WhiteQueenSide = 2, BlackKingSide = 4, BlackQueenSide = 8;

    private static readonly (int df, int dr)[] KnightSteps = [(1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)];
    private static readonly (int df, int dr)[] KingSteps = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)];
    private static readonly (int df, int dr)[] DiagonalSteps = [(1, 1), (-1, 1), (-1, -1), (1, -1)];
    private static readonly (int df, int dr)[] StraightSteps = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private readonly sbyte[] _board;
    private List<Move>? _legal;

    private ChessPosition(sbyte[] board, bool whiteToMove, int castling, int enPassant, int halfMove, int fullMove)
    {
        _board = board;
        WhiteToMove = whiteToMove;
        Castling = castling;
        EnPassant = enPassant;
        HalfMove = halfMove;
        FullMove = fullMove;
    }

    public bool WhiteToMove { get; }
    public int Castling { get; }
    public int EnPassant { get; }          // the square a pawn can capture onto en passant, or -1
    public int HalfMove { get; }           // half moves since the last pawn move or capture
    public int FullMove { get; }

    /// <summary>The piece on a square: 0 empty, 1-6 white, -1 to -6 black.</summary>
    public int At(int square) => _board[square];

    public static ChessPosition Start() => FromFen(StartFen);

    // ---- FEN ----

    public static ChessPosition FromFen(string fen)
    {
        var parts = fen.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 4) throw new FormatException("Ogiltig FEN.");
        var board = new sbyte[64];
        var ranks = parts[0].Split('/');
        if (ranks.Length != 8) throw new FormatException("Ogiltig FEN.");
        for (var r = 0; r < 8; r++)
        {
            var file = 0;
            foreach (var c in ranks[r])
            {
                if (char.IsDigit(c)) { file += c - '0'; continue; }
                var kind = char.ToLowerInvariant(c) switch
                {
                    'p' => Piece.Pawn, 'n' => Piece.Knight, 'b' => Piece.Bishop, 'r' => Piece.Rook, 'q' => Piece.Queen, 'k' => Piece.King,
                    _ => throw new FormatException("Ogiltig FEN."),
                };
                if (file > 7) throw new FormatException("Ogiltig FEN.");
                board[(7 - r) * 8 + file++] = (sbyte)(char.IsUpper(c) ? kind : -kind);
            }
        }
        var castling = 0;
        foreach (var c in parts[2])
            castling |= c switch { 'K' => WhiteKingSide, 'Q' => WhiteQueenSide, 'k' => BlackKingSide, 'q' => BlackQueenSide, _ => 0 };
        var ep = parts[3] == "-" ? -1 : Move.ParseSquare(parts[3]);
        return new ChessPosition(board, parts[1] == "w", castling, ep,
            parts.Length > 4 ? int.Parse(parts[4]) : 0, parts.Length > 5 ? int.Parse(parts[5]) : 1);
    }

    public string ToFen()
    {
        var sb = new StringBuilder();
        for (var r = 7; r >= 0; r--)
        {
            var empty = 0;
            for (var f = 0; f < 8; f++)
            {
                var p = _board[r * 8 + f];
                if (p == 0) { empty++; continue; }
                if (empty > 0) { sb.Append(empty); empty = 0; }
                var ch = "pnbrqk"[Math.Abs(p) - 1];
                sb.Append(p > 0 ? char.ToUpperInvariant(ch) : ch);
            }
            if (empty > 0) sb.Append(empty);
            if (r > 0) sb.Append('/');
        }
        sb.Append(WhiteToMove ? " w " : " b ");
        if (Castling == 0) sb.Append('-');
        else
        {
            if ((Castling & WhiteKingSide) != 0) sb.Append('K');
            if ((Castling & WhiteQueenSide) != 0) sb.Append('Q');
            if ((Castling & BlackKingSide) != 0) sb.Append('k');
            if ((Castling & BlackQueenSide) != 0) sb.Append('q');
        }
        sb.Append(' ').Append(EnPassant < 0 ? "-" : Move.SquareName(EnPassant)).Append(' ').Append(HalfMove).Append(' ').Append(FullMove);
        return sb.ToString();
    }

    /// <summary>The position without the move counters: two equal keys are the same position for the repetition rule.</summary>
    public string RepetitionKey()
    {
        var fen = ToFen();
        var cut = fen.LastIndexOf(' ');
        cut = fen.LastIndexOf(' ', cut - 1);
        return fen[..cut];
    }

    // ---- Attacks and check ----

    private static bool OnBoard(int file, int rank) => file is >= 0 and < 8 && rank is >= 0 and < 8;

    private bool IsAttacked(int square, bool byWhite)
    {
        int file = square % 8, rank = square / 8;
        var sign = byWhite ? 1 : -1;

        var pawnRank = rank + (byWhite ? -1 : 1);   // a white pawn attacks upwards, so it stands one rank below
        foreach (var df in new[] { -1, 1 })
            if (OnBoard(file + df, pawnRank) && _board[pawnRank * 8 + file + df] == sign * Piece.Pawn) return true;

        foreach (var (df, dr) in KnightSteps)
            if (OnBoard(file + df, rank + dr) && _board[(rank + dr) * 8 + file + df] == sign * Piece.Knight) return true;

        foreach (var (df, dr) in KingSteps)
            if (OnBoard(file + df, rank + dr) && _board[(rank + dr) * 8 + file + df] == sign * Piece.King) return true;

        foreach (var (df, dr) in DiagonalSteps)
            if (SliderHits(file, rank, df, dr, sign, Piece.Bishop)) return true;
        foreach (var (df, dr) in StraightSteps)
            if (SliderHits(file, rank, df, dr, sign, Piece.Rook)) return true;
        return false;
    }

    private bool SliderHits(int file, int rank, int df, int dr, int sign, int slider)
    {
        for (int f = file + df, r = rank + dr; OnBoard(f, r); f += df, r += dr)
        {
            var p = _board[r * 8 + f];
            if (p == 0) continue;
            return p == sign * slider || p == sign * Piece.Queen;
        }
        return false;
    }

    public bool InCheck(bool white)
    {
        var king = Array.IndexOf(_board, (sbyte)(white ? Piece.King : -Piece.King));
        return king >= 0 && IsAttacked(king, !white);
    }

    public bool InCheck() => InCheck(WhiteToMove);

    // ---- Moves ----

    public IReadOnlyList<Move> LegalMoves()
    {
        if (_legal is not null) return _legal;
        var result = new List<Move>(40);
        foreach (var m in PseudoLegal())
            if (!Apply(m).InCheck(WhiteToMove)) result.Add(m);
        return _legal = result;
    }

    private IEnumerable<Move> PseudoLegal()
    {
        var sign = WhiteToMove ? 1 : -1;
        for (var from = 0; from < 64; from++)
        {
            var p = _board[from];
            if (p == 0 || Math.Sign(p) != sign) continue;
            int file = from % 8, rank = from / 8;

            switch (Math.Abs(p))
            {
                case Piece.Pawn:
                    foreach (var m in PawnMoves(from, file, rank, sign)) yield return m;
                    break;
                case Piece.Knight:
                    foreach (var (df, dr) in KnightSteps)
                        if (OnBoard(file + df, rank + dr) && Math.Sign(_board[(rank + dr) * 8 + file + df]) != sign)
                            yield return new Move(from, (rank + dr) * 8 + file + df);
                    break;
                case Piece.King:
                    foreach (var (df, dr) in KingSteps)
                        if (OnBoard(file + df, rank + dr) && Math.Sign(_board[(rank + dr) * 8 + file + df]) != sign)
                            yield return new Move(from, (rank + dr) * 8 + file + df);
                    foreach (var m in CastlingMoves(from)) yield return m;
                    break;
                default:
                    if (Math.Abs(p) != Piece.Rook)
                        foreach (var (df, dr) in DiagonalSteps)
                            foreach (var m in Slide(from, file, rank, df, dr, sign)) yield return m;
                    if (Math.Abs(p) != Piece.Bishop)
                        foreach (var (df, dr) in StraightSteps)
                            foreach (var m in Slide(from, file, rank, df, dr, sign)) yield return m;
                    break;
            }
        }
    }

    private IEnumerable<Move> Slide(int from, int file, int rank, int df, int dr, int sign)
    {
        for (int f = file + df, r = rank + dr; OnBoard(f, r); f += df, r += dr)
        {
            var target = _board[r * 8 + f];
            if (Math.Sign(target) == sign) yield break;
            yield return new Move(from, r * 8 + f);
            if (target != 0) yield break;
        }
    }

    private IEnumerable<Move> PawnMoves(int from, int file, int rank, int sign)
    {
        var next = rank + sign;
        if (next is < 0 or > 7) yield break;
        var lastRank = sign == 1 ? 7 : 0;
        var startRank = sign == 1 ? 1 : 6;

        if (_board[next * 8 + file] == 0)
        {
            foreach (var m in WithPromotions(from, next * 8 + file, next == lastRank)) yield return m;
            if (rank == startRank && _board[(rank + 2 * sign) * 8 + file] == 0)
                yield return new Move(from, (rank + 2 * sign) * 8 + file);
        }
        foreach (var df in new[] { -1, 1 })
        {
            if (!OnBoard(file + df, next)) continue;
            var to = next * 8 + file + df;
            if (Math.Sign(_board[to]) == -sign || to == EnPassant)
                foreach (var m in WithPromotions(from, to, next == lastRank)) yield return m;
        }
    }

    private static IEnumerable<Move> WithPromotions(int from, int to, bool promotes)
    {
        if (!promotes) { yield return new Move(from, to); yield break; }
        foreach (var kind in new[] { Piece.Queen, Piece.Rook, Piece.Bishop, Piece.Knight })
            yield return new Move(from, to, kind);
    }

    private IEnumerable<Move> CastlingMoves(int from)
    {
        var white = WhiteToMove;
        var home = white ? 4 : 60;
        if (from != home || InCheck(white)) yield break;
        var king = white ? Piece.King : -Piece.King;
        var rook = white ? Piece.Rook : -Piece.Rook;
        var kingSide = white ? WhiteKingSide : BlackKingSide;
        var queenSide = white ? WhiteQueenSide : BlackQueenSide;

        if ((Castling & kingSide) != 0 && _board[home] == king && _board[home + 3] == rook
            && _board[home + 1] == 0 && _board[home + 2] == 0
            && !IsAttacked(home + 1, !white) && !IsAttacked(home + 2, !white))
            yield return new Move(home, home + 2);

        if ((Castling & queenSide) != 0 && _board[home] == king && _board[home - 4] == rook
            && _board[home - 1] == 0 && _board[home - 2] == 0 && _board[home - 3] == 0
            && !IsAttacked(home - 1, !white) && !IsAttacked(home - 2, !white))
            yield return new Move(home, home - 2);
    }

    /// <summary>Plays a move (it must be a legal one) and returns the new position.</summary>
    public ChessPosition Apply(Move move)
    {
        var board = (sbyte[])_board.Clone();
        var piece = board[move.From];
        var captured = board[move.To];
        var kind = Math.Abs(piece);
        var sign = Math.Sign(piece);

        board[move.From] = 0;
        board[move.To] = move.Promotion != 0 ? (sbyte)(sign * move.Promotion) : piece;

        if (kind == Piece.Pawn && move.To == EnPassant && captured == 0 && move.From % 8 != move.To % 8)
            board[move.To - sign * 8] = 0;                                    // en passant: the captured pawn is behind the target

        if (kind == Piece.King && Math.Abs(move.To - move.From) == 2)          // castling: the rook jumps over the king
        {
            var kingSide = move.To > move.From;
            var rookFrom = kingSide ? move.From + 3 : move.From - 4;
            var rookTo = kingSide ? move.From + 1 : move.From - 1;
            board[rookTo] = board[rookFrom];
            board[rookFrom] = 0;
        }

        var castling = Castling;
        if (kind == Piece.King) castling &= sign == 1 ? ~(WhiteKingSide | WhiteQueenSide) : ~(BlackKingSide | BlackQueenSide);
        foreach (var sq in new[] { move.From, move.To })
            castling &= sq switch { 0 => ~WhiteQueenSide, 7 => ~WhiteKingSide, 56 => ~BlackQueenSide, 63 => ~BlackKingSide, _ => ~0 };

        var ep = kind == Piece.Pawn && Math.Abs(move.To - move.From) == 16 ? (move.From + move.To) / 2 : -1;
        var half = kind == Piece.Pawn || captured != 0 ? 0 : HalfMove + 1;
        return new ChessPosition(board, !WhiteToMove, castling, ep, half, WhiteToMove ? FullMove : FullMove + 1);
    }

    /// <summary>Finds the legal move that matches text like "e2e4" or "e7e8q". Null if there is none.</summary>
    public Move? ParseUci(string uci)
    {
        if (uci is null || uci.Length is < 4 or > 5) return null;
        foreach (var m in LegalMoves())
            if (string.Equals(m.Uci, uci, StringComparison.OrdinalIgnoreCase)) return m;
        return null;
    }

    // ---- Result ----

    public Outcome Outcome()
    {
        if (LegalMoves().Count == 0) return InCheck() ? Chess.Outcome.Checkmate : Chess.Outcome.Stalemate;
        if (HasInsufficientMaterial()) return Chess.Outcome.InsufficientMaterial;
        if (HalfMove >= 100) return Chess.Outcome.FiftyMoves;
        return Chess.Outcome.Ongoing;
    }

    private bool HasInsufficientMaterial()
    {
        var bishopColours = new HashSet<int>();
        var minors = 0;
        var bishops = 0;
        for (var sq = 0; sq < 64; sq++)
        {
            var kind = Math.Abs(_board[sq]);
            if (kind is 0 or Piece.King) continue;
            if (kind is Piece.Pawn or Piece.Rook or Piece.Queen) return false;
            minors++;
            if (kind == Piece.Bishop) { bishops++; bishopColours.Add((sq % 8 + sq / 8) % 2); }
        }
        // a lone minor piece cannot mate, and neither can bishops that all stay on one colour
        return minors <= 1 || (bishops == minors && bishopColours.Count == 1);
    }

    // ---- Written moves (SAN) ----

    /// <summary>The move in the usual chess notation, such as "Nf3", "exd5", "O-O" or "Qxh7#".</summary>
    public string San(Move move)
    {
        var piece = Math.Abs(_board[move.From]);
        var after = Apply(move);
        var suffix = after.LegalMoves().Count == 0 ? (after.InCheck() ? "#" : "") : after.InCheck() ? "+" : "";

        if (piece == Piece.King && Math.Abs(move.To - move.From) == 2)
            return (move.To > move.From ? "O-O" : "O-O-O") + suffix;

        var capture = _board[move.To] != 0 || (piece == Piece.Pawn && move.From % 8 != move.To % 8);
        var sb = new StringBuilder();
        if (piece == Piece.Pawn)
        {
            if (capture) sb.Append((char)('a' + move.From % 8)).Append('x');
        }
        else
        {
            sb.Append(" PNBRQK"[piece]);
            var rivals = LegalMoves().Where(m => m.To == move.To && m.From != move.From && Math.Abs(_board[m.From]) == piece).ToList();
            if (rivals.Count > 0)
            {
                if (rivals.All(m => m.From % 8 != move.From % 8)) sb.Append((char)('a' + move.From % 8));
                else if (rivals.All(m => m.From / 8 != move.From / 8)) sb.Append(move.From / 8 + 1);
                else sb.Append(Move.SquareName(move.From));
            }
            if (capture) sb.Append('x');
        }
        sb.Append(Move.SquareName(move.To));
        if (move.Promotion != 0) sb.Append('=').Append(" PNBRQK"[move.Promotion]);
        return sb + suffix;
    }

    /// <summary>The number of move sequences of the given length (used to prove that the rules are right).</summary>
    public long Perft(int depth)
    {
        if (depth == 0) return 1;
        var moves = LegalMoves();
        if (depth == 1) return moves.Count;
        return moves.Sum(m => Apply(m).Perft(depth - 1));
    }
}
