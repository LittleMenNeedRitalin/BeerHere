namespace BeerHere.Domain.SharedKernel;

/// <summary>A rectangular map area (south-west to north-east). Does not cross the antimeridian.</summary>
public sealed record GeoBounds
{
    public double South { get; }
    public double West { get; }
    public double North { get; }
    public double East { get; }

    public GeoBounds(double south, double west, double north, double east)
    {
        if (!IsLat(south) || !IsLat(north)) throw new DomainException("Latitud måste vara mellan -90 och 90.");
        if (!IsLon(west) || !IsLon(east)) throw new DomainException("Longitud måste vara mellan -180 och 180.");
        if (south >= north || west >= east) throw new DomainException("Det kartområdet funkar inte. Panorera lite och testa igen.");
        South = south; West = west; North = north; East = east;
    }

    public double LatSpan => North - South;
    public double LonSpan => East - West;
    public GeoPosition Center => new((South + North) / 2, (West + East) / 2);

    /// <summary>Grows the box outwards to a grid, so nearby viewports map to the same (cacheable) area.</summary>
    public GeoBounds SnapOutward(double grid) => new(
        Math.Max(-90, Math.Floor(South / grid) * grid),
        Math.Max(-180, Math.Floor(West / grid) * grid),
        Math.Min(90, Math.Ceiling(North / grid) * grid),
        Math.Min(180, Math.Ceiling(East / grid) * grid));

    private static bool IsLat(double v) => !double.IsNaN(v) && v is >= -90 and <= 90;
    private static bool IsLon(double v) => !double.IsNaN(v) && v is >= -180 and <= 180;
}
