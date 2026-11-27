using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Tests;

public class GeoBoundsTests
{
    [Fact]
    public void Center_and_spans()
    {
        var b = new GeoBounds(59.0, 18.0, 59.2, 18.4);
        Assert.Equal(0.2, b.LatSpan, 6);
        Assert.Equal(0.4, b.LonSpan, 6);
        Assert.Equal(59.1, b.Center.Latitude, 6);
        Assert.Equal(18.2, b.Center.Longitude, 6);
    }

    [Theory]
    [InlineData(59.2, 18.0, 59.0, 18.4)]  // south > north
    [InlineData(59.0, 18.4, 59.2, 18.0)]  // west > east
    [InlineData(-91, 0, 0, 1)]
    [InlineData(0, 0, 91, 1)]
    [InlineData(0, -181, 1, 1)]
    [InlineData(double.NaN, 0, 1, 1)]
    public void Invalid_bounds_throw(double s, double w, double n, double e) =>
        Assert.Throws<DomainException>(() => new GeoBounds(s, w, n, e));

    [Fact]
    public void SnapOutward_contains_original_and_is_stable_for_nearby_views()
    {
        var a = new GeoBounds(59.3012, 18.0213, 59.3112, 18.0413).SnapOutward(0.01);
        var b = new GeoBounds(59.3015, 18.0216, 59.3115, 18.0416).SnapOutward(0.01);

        Assert.True(a.South <= 59.3012 && a.West <= 18.0213 && a.North >= 59.3112 && a.East >= 18.0413);
        Assert.Equal(a.South, b.South, 9);
        Assert.Equal(a.West, b.West, 9);
    }
}
