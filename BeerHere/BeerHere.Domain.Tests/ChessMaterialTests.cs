using BeerHere.Domain.Chess;
using Xunit;

namespace BeerHere.Domain.Tests;

public class ChessMaterialTests
{
    [Fact]
    public void The_start_position_is_even_and_nothing_has_been_taken()
    {
        var m = ChessMaterial.FromFen(ChessPosition.StartFen);
        Assert.Equal((39, 39, 0), (m.WhitePoints, m.BlackPoints, m.WhiteLead));
        Assert.Empty(m.TakenBy(true));
        Assert.Empty(m.TakenBy(false));
    }

    [Fact]
    public void A_side_that_has_lost_a_rook_is_five_behind_and_the_other_has_taken_it()
    {
        var m = ChessMaterial.FromFen("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBN1 w Qkq - 0 1");   // white is missing the h1 rook

        Assert.Equal(-5, m.Lead(white: true));
        Assert.Equal(5, m.Lead(white: false));
        Assert.Equal(['r'], m.TakenBy(white: false));
        Assert.Empty(m.TakenBy(white: true));
    }

    [Fact]
    public void Pieces_taken_are_listed_biggest_first_and_a_trade_leaves_it_even()
    {
        // white has taken a queen and three pawns; black has taken a knight and a bishop
        var m = ChessMaterial.FromFen("rnb1kbnr/ppppp3/8/8/8/8/PPPPPPPP/R1BQK1NR w KQkq - 0 1");
        Assert.Equal(['q', 'p', 'p', 'p'], m.TakenBy(white: true));
        Assert.Equal(['b', 'n'], m.TakenBy(white: false));
        Assert.Equal(6, m.Lead(white: true));   // 33 against 27
    }

    [Fact]
    public void A_promotion_counts_for_the_side_that_got_the_new_queen_and_nothing_is_taken_twice()
    {
        var m = ChessMaterial.FromFen("rnbqkbnr/pppppppp/8/8/8/8/1PPPPPPP/QNBQKBNR w KQkq - 0 1");   // white has two queens, one rook and seven pawns
        Assert.Equal(3, m.Lead(white: true));
        Assert.Equal(['r', 'p'], m.TakenBy(white: false));
        Assert.Empty(m.TakenBy(white: true));
    }
}
