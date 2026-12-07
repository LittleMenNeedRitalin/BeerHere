using BeerHere.Application.Stout;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class SplitGTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    [Theory]
    [InlineData(0.30, 0.60, 0.45, 100)]    // exactly half
    [InlineData(0.30, 0.60, 0.30, 0)]      // the beer is still at the very top
    [InlineData(0.20, 0.60, 0.50, 50)]     // a quarter of the G from the foot: 25 % off
    [InlineData(0.20, 0.60, 0.35, 75)]
    public void The_score_is_how_close_the_beer_line_is_to_the_middle_of_the_G(double top, double bottom, double line, double score)
    {
        // (the first case has the line at 0.45 = (0.30 + 0.60) / 2)
        Assert.Equal(score, SplitTheG.Score(SplitTheG.Ratio(top, bottom, line)), 1);
    }

    [Fact]
    public void A_G_that_is_too_small_to_measure_is_refused()
    {
        Assert.Throws<DomainException>(() => SplitTheG.Ratio(0.5, 0.505, 0.5));
    }

    [Fact]
    public void Verdict_tells_which_side_you_missed_on()
    {
        Assert.Contains("snål", SplitTheG.Verdict(0.6));
        Assert.Contains("förbi", SplitTheG.Verdict(0.4));
        Assert.Contains("Perfekt", SplitTheG.Verdict(0.505));
    }

    [Fact]
    public async Task A_split_is_saved_makes_the_bar_a_stout_bar_and_shows_on_the_friend_board_with_a_private_photo()
    {
        await using var app = await TestApp.CreateAsync();
        var (me, friend, stranger) = (await app.AddUserAsync("Abbe"), await app.AddUserAsync("Kompis"), await app.AddUserAsync("Okänd"));
        await app.BefriendAsync(me, friend);

        var result = await app.RunAsync(sp => sp.GetRequiredService<StoutService>().SubmitAsync(me, "osm:node/1", "The Dubliner", 59.3, 18.0, Jpeg, 0.2, 0.6, 0.4));
        Assert.Equal(100, result.Score);
        Assert.True(result.NewBest);

        var worse = await app.RunAsync(sp => sp.GetRequiredService<StoutService>().SubmitAsync(me, "osm:node/1", "The Dubliner", 59.3, 18.0, Jpeg, 0.2, 0.6, 0.5));
        Assert.False(worse.NewBest);

        var bars = await app.RunAsync(sp => sp.GetRequiredService<StoutService>().StoutBarsAsync(["osm:node/1", "osm:node/2"]));
        Assert.Equal(2, bars["osm:node/1"]);   // two people-pours so far
        Assert.False(bars.ContainsKey("osm:node/2"));

        var board = await app.RunAsync(sp => sp.GetRequiredService<StoutService>().BoardAsync(friend));
        Assert.Single(board.Friends);            // one row per person: the best
        Assert.Equal(100, board.Friends[0].Score);

        Assert.NotNull(await app.RunAsync(sp => sp.GetRequiredService<StoutService>().GetPhotoAsync(friend, result.Id)));
        Assert.Null(await app.RunAsync(sp => sp.GetRequiredService<StoutService>().GetPhotoAsync(stranger, result.Id)));
    }

    [Fact]
    public async Task A_picture_that_is_not_a_jpeg_or_marks_outside_the_photo_are_refused()
    {
        await using var app = await TestApp.CreateAsync();
        var me = await app.AddUserAsync("Abbe");

        await Assert.ThrowsAsync<DomainException>(() => app.RunAsync(sp => sp.GetRequiredService<StoutService>().SubmitAsync(me, "b", "Bar", 0, 0, [1, 2, 3, 4, 5], 0.2, 0.6, 0.4)));
        await Assert.ThrowsAsync<DomainException>(() => app.RunAsync(sp => sp.GetRequiredService<StoutService>().SubmitAsync(me, "b", "Bar", 0, 0, Jpeg, 0.2, 0.6, 1.4)));
    }
}
