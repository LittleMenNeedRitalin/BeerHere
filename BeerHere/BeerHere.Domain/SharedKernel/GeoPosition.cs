namespace BeerHere.Domain.SharedKernel;

/// <summary>WGS84 coordinate value object.</summary>
public sealed record GeoPosition
{
    private const double EarthRadiusKm = 6371.0088;

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }

    private GeoPosition() { } // EF Core

    public GeoPosition(double latitude, double longitude)
    {
        if (double.IsNaN(latitude) || latitude is < -90 or > 90)
            throw new DomainException("Latitud måste vara mellan -90 och 90.");
        if (double.IsNaN(longitude) || longitude is < -180 or > 180)
            throw new DomainException("Longitud måste vara mellan -180 och 180.");
        Latitude = latitude;
        Longitude = longitude;
    }

    /// <summary>Rounds to a grid (in degrees) so a stored position only reveals roughly where someone is.</summary>
    public GeoPosition Coarsen(double gridDegrees) => new(
        Math.Round(Latitude / gridDegrees) * gridDegrees,
        Math.Round(Longitude / gridDegrees) * gridDegrees);

    /// <summary>Haversine distance in kilometres.</summary>
    public double DistanceKmTo(GeoPosition other)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(other.Latitude - Latitude);
        var dLon = Rad(other.Longitude - Longitude);
        var a = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(Rad(Latitude)) * Math.Cos(Rad(other.Latitude)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Sqrt(a));
    }
}
