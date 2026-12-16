using System.Globalization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Lykke.Web;

/// <summary>Model shared by every copied page: the notice and the events the staff have added.</summary>
public sealed class SiteModel(LykkeStore store, PreviewDraft drafts, TimeProvider time, IConfiguration config) : PageModel
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>Only a signed-in admin can see the unsaved draft, and only with ?preview=1. Everyone else always gets what is saved.</summary>
    public bool IsPreview => Request.Query["preview"] == "1" && User.Identity?.IsAuthenticated == true && drafts.Get() is not null;

    private LykkeLive Live => IsPreview ? drafts.Get()! : store.Get();

    public LykkeBanner Banner => Live.Banner;

    /// <summary>The "proposal" tag in the corner. Switch off with Site:PrototypeNote=false when the bar has approved the page.</summary>
    public bool ShowNote => !string.Equals(config["Site:PrototypeNote"], "false", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<LykkeEvent> Upcoming
    {
        get
        {
            var today = Sweden.Today(time).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Live.Events.Where(e => string.CompareOrdinal(e.Date, today) >= 0).ToList();
        }
    }

    public static string Day(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("%d", En);
    public static string Month(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MMM", En).ToUpperInvariant();
    public static string Weekday(LykkeEvent e) => DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dddd", En);
    public static string ImageUrl(string name) => "/uploads/" + name;
    public static string Kind(LykkeEvent e) => e.Kind == "concert" ? "Concert" : "Event";

    public void OnGet() => Response.Headers.CacheControl = IsPreview ? "no-store" : "no-cache";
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
