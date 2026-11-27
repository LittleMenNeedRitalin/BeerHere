using System.Globalization;

namespace BeerHere.Application.Common;

/// <summary>Converts between UTC and Swedish local time (the app's display time zone).</summary>
public static class SwedishTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("sv-SE");

    public static DateTime ToLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Zone).DateTime;

    public static DateTimeOffset FromLocal(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, Zone.GetUtcOffset(unspecified));
    }

    /// <summary>For example "fre 27 nov 15:00".</summary>
    public static string Format(DateTimeOffset utc) => ToLocal(utc).ToString("ddd d MMM HH:mm", Culture);
}
