using BeerHere.Domain;
using BeerHere.Domain.Chess;
using Xunit;

namespace BeerHere.Domain.Tests;

public class ChessRulesTests
{
    // Known move counts for well-known positions. If these match, the rules (castling, en passant, promotion, pins, check) are right.
    [Theory]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 1, 20)]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 2, 400)]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 3, 8902)]
    [InlineData("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", 4, 197281)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 1, 48)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 2, 2039)]
    [InlineData("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", 3, 97862)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 3, 2812)]
    [InlineData("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", 4, 43238)]
    [InlineData("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", 3, 9467)]
    [InlineData("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", 3, 62379)]
    public void Move_counts_match_the_known_values(string fen, int depth, long expected) =>
        Assert.Equal(expected, ChessPosition.FromFen(fen).Perft(depth));

    [Fact]
    public void Fen_round_trips()
    {
        var fen = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1";
        Assert.Equal(fen, ChessPosition.FromFen(fen).ToFen());
    }

    [Fact]
    public void Fools_mate_is_checkmate_and_written_correctly()
    {
        var p = ChessPosition.Start();
        var notation = new List<string>();
        foreach (var uci in new[] { "f2f3", "e7e5", "g2g4", "d8h4" })
        {
            var m = p.ParseUci(uci)!.Value;
            notation.Add(p.San(m));
            p = p.Apply(m);
        }
        Assert.Equal(["f3", "e5", "g4", "Qh4#"], notation);
        Assert.Equal(Outcome.Checkmate, p.Outcome());
    }

    [Fact]
    public void Stalemate_and_insufficient_material_are_draws()
    {
        Assert.Equal(Outcome.Stalemate, ChessPosition.FromFen("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1").Outcome());
        Assert.Equal(Outcome.InsufficientMaterial, ChessPosition.FromFen("8/8/4k3/8/8/3K4/8/6N1 w - - 0 1").Outcome());
        Assert.Equal(Outcome.Ongoing, ChessPosition.FromFen("8/8/4k3/8/8/3K4/8/6R1 w - - 0 1").Outcome());
    }

    [Fact]
    public void Illegal_moves_are_refused()
    {
        var p = ChessPosition.Start();
        Assert.Null(p.ParseUci("e2e5"));      // a pawn cannot jump three squares
        Assert.Null(p.ParseUci("e7e5"));      // not black's turn
        Assert.Null(p.ParseUci("zz"));
        Assert.NotNull(p.ParseUci("g1f3"));
    }

    [Fact]
    public void Castling_en_passant_and_promotion_are_written_in_the_usual_way()
    {
        var castle = ChessPosition.FromFen("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");
        Assert.Equal("O-O", castle.San(castle.ParseUci("e1g1")!.Value));
        Assert.Equal("O-O-O", castle.San(castle.ParseUci("e1c1")!.Value));

        var ep = ChessPosition.FromFen("4k3/8/8/3pP3/8/8/8/4K3 w - d6 0 1");
        Assert.Equal("exd6", ep.San(ep.ParseUci("e5d6")!.Value));

        var promo = ChessPosition.FromFen("4k3/P7/8/8/8/8/8/4K3 w - - 0 1");
        Assert.Equal("a8=Q+", promo.San(promo.ParseUci("a7a8q")!.Value));
    }

    [Fact]
    public void Two_knights_that_can_reach_the_same_square_are_told_apart()
    {
        var p = ChessPosition.FromFen("4k3/8/8/8/8/5N2/8/1N2K3 w - - 0 1");
        Assert.Equal("Nbd2", p.San(p.ParseUci("b1d2")!.Value));
    }
}

public class ItemTests
{
    [Theory]
    [InlineData(0.0, Items.Wear.FactoryNew)]
    [InlineData(0.0699, Items.Wear.FactoryNew)]
    [InlineData(0.07, Items.Wear.MinimalWear)]
    [InlineData(0.1499, Items.Wear.MinimalWear)]
    [InlineData(0.15, Items.Wear.FieldTested)]
    [InlineData(0.3799, Items.Wear.FieldTested)]
    [InlineData(0.38, Items.Wear.WellWorn)]
    [InlineData(0.4499, Items.Wear.WellWorn)]
    [InlineData(0.45, Items.Wear.BattleScarred)]
    [InlineData(0.9999, Items.Wear.BattleScarred)]
    public void The_float_decides_the_tier_at_exactly_the_documented_limits(double value, Items.Wear expected) =>
        Assert.Equal(expected, Items.WearTiers.FromFloat(value));

    [Fact]
    public void The_tiers_are_as_common_as_their_ranges_are_wide()
    {
        var random = new Random(12345);
        var counts = new int[5];
        const int n = 200_000;
        for (var i = 0; i < n; i++) counts[(int)Items.WearTiers.FromFloat(Items.WearTiers.Roll(random))]++;

        double Share(Items.Wear w) => counts[(int)w] / (double)n;
        Assert.InRange(Share(Items.Wear.FactoryNew), 0.065, 0.075);     // 7 %
        Assert.InRange(Share(Items.Wear.MinimalWear), 0.075, 0.085);    // 8 %
        Assert.InRange(Share(Items.Wear.FieldTested), 0.22, 0.24);      // 23 %
        Assert.InRange(Share(Items.Wear.WellWorn), 0.065, 0.075);       // 7 %
        Assert.InRange(Share(Items.Wear.BattleScarred), 0.54, 0.56);    // 55 %
    }

    [Fact]
    public void A_roll_is_never_one_or_negative()
    {
        var random = new Random(1);
        for (var i = 0; i < 100_000; i++) Assert.InRange(Items.WearTiers.Roll(random), 0, 0.9999);
    }

    [Fact]
    public void A_bar_always_has_the_same_three_different_items()
    {
        var a = Items.BarItems.ForBar("osm:node/123", "Pelikan");
        var b = Items.BarItems.ForBar("osm:node/123", "Pelikan");

        Assert.Equal(a.Select(i => i.Kind.Key), b.Select(i => i.Kind.Key));
        Assert.Equal(Items.BarItems.ItemsPerBar, a.Select(i => i.Kind.Key).Distinct().Count());
    }

    [Fact]
    public void Different_bars_have_different_items()
    {
        var sets = Enumerable.Range(1, 40).Select(i => string.Join(",", Items.BarItems.ForBar($"osm:node/{i}", "Bar").Select(x => x.Kind.Key))).Distinct().ToList();
        Assert.True(sets.Count > 15, $"only {sets.Count} different sets in 40 bars");
    }

    [Theory]
    [InlineData("Pelikan", "Pelikans underlägg")]
    [InlineData("Kvarnen", "Kvarnens underlägg")]
    [InlineData("Loopen Bar", "Loopen Bars underlägg")]
    [InlineData("Wirströms Pub", "Wirströms Pubs underlägg")]
    [InlineData("Bar Max", "Bar Max underlägg")]
    public void Item_names_use_the_barname_in_the_possessive(string bar, string expected)
    {
        var item = new Items.BarItem("x", bar, Items.BarItems.Find("underlagg")!);
        Assert.Equal(expected, item.Name);
    }

    [Fact]
    public void The_cleaner_the_item_the_more_it_is_worth()
    {
        var values = Enum.GetValues<Items.Wear>().Select(Items.WearTiers.Value).ToList();
        Assert.Equal(values.OrderByDescending(v => v), values);
    }
}
