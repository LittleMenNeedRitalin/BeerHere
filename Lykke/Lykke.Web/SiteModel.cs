using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Lykke.Web;

/// <summary>Model shared by every copied page: the notice and the events the staff have added.</summary>
public sealed class SiteModel(LykkeStore store, TimeProvider time, IConfiguration config) : PageModel
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    public LykkeBanner Banner => store.Get().Banner;

    /// <summary>The "proposal" tag in the corner. Switch off with Site:PrototypeNote=false when the bar has approved the page.</summary>
    public bool ShowNote => !string.Equals(config["Site:PrototypeNote"], "false", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<LykkeEvent> Upcoming
    {
        get
        {
            var today = Sweden.Today(time).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return store.Get().Events.Where(e => string.CompareOrdinal(e.Date, today) >= 0).ToList();
        }
    }

    public static string Day(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("%d", En);
    public static string Month(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MMM", En).ToUpperInvariant();
    public static string Weekday(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dddd", En);
    public static string Kind(LykkeEvent e) => e.Kind == "concert" ? "Concert" : "Event";

    public void OnGet() => Response.Headers.CacheControl = "no-cache";
}

public static class Sweden
{
    private static readonly TimeZoneInfo Zone = Find();

    private static TimeZoneInfo Find()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("CET", TimeSpan.FromHours(1), "CET", "CET"); }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.CreateCustomTimeZone("CET", TimeSpan.FromHours(1), "CET", "CET"); }
    }

    public static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone).DateTime);
}
