using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Tests;

public class GeoPositionTests
{
    [Fact]
    public void Stockholm_to_Gothenburg_is_about_400_km()
    {
        var sthlm = new GeoPosition(59.3293, 18.0686);
        var gbg = new GeoPosition(57.7089, 11.9746);
        Assert.InRange(sthlm.DistanceKmTo(gbg), 390, 410);
    }

    [Fact]
    public void Same_point_has_zero_distance()
    {
        var p = new GeoPosition(10, 10);
        Assert.Equal(0, p.DistanceKmTo(p), 6);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, -181)]
    [InlineData(double.NaN, 0)]
    public void Out_of_range_throws(double lat, double lon) =>
        Assert.Throws<DomainException>(() => new GeoPosition(lat, lon));
}
