using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Lykke.Web.Pages.Admin;

public sealed class BannerInput { public bool On { get; set; } public string? Text { get; set; } public string? Link { get; set; } }

public sealed class EventInput
{
    public string? Id { get; set; }
    public string? Date { get; set; }
    public string? Time { get; set; }
    public string? Kind { get; set; } = "concert";
    public string? Title { get; set; }
    public string? Text { get; set; }
    public string? Link { get; set; }
}

public sealed class IndexModel(LykkeStore store, TimeProvider time) : PageModel
{
    [BindProperty] public BannerInput Banner { get; set; } = new();
    [BindProperty] public List<EventInput> Events { get; set; } = [];
    public string? Message { get; private set; }
    public bool IsError { get; private set; }

    public void OnGet() => Load(store.Get());

    public IActionResult OnPostAdd()
    {
        ModelState.Clear();   // show the values as they are in the model, not the posted ones
        Events.Add(new EventInput { Date = Sweden.Today(time).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Time = "20:00", Kind = "concert" });
        return Page();
    }

    public IActionResult OnPostRemove(int index)
    {
        ModelState.Clear();
        if (index >= 0 && index < Events.Count) Events.RemoveAt(index);
        return Page();
    }

    public IActionResult OnPostSave()
    {
        ModelState.Clear();
        var wanted = Events.Count;
        var saved = store.Save(new LykkeLive(
            new LykkeBanner(Banner.On, Banner.Text ?? "", Banner.Link ?? ""),
            Events.Select(e => new LykkeEvent(e.Id ?? "", e.Date ?? "", e.Time ?? "", e.Kind ?? "event", e.Title ?? "", e.Text ?? "", e.Link ?? "")).ToList()));
        Load(saved);
        var skipped = wanted - saved.Events.Count;
        Message = skipped > 0 ? $"Sparat. {skipped} rad(er) hoppades över: titel och datum måste fyllas i." : "Sparat.";
        IsError = skipped > 0;
        return Page();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await HttpContext.SignOutAsync(Lykke.Web.Admin.Scheme);
        return RedirectToPage("Login");
    }

    private void Load(LykkeLive data)
    {
        Banner = new BannerInput { On = data.Banner.On, Text = data.Banner.Text, Link = data.Banner.Link };
        Events = data.Events.Select(e => new EventInput { Id = e.Id, Date = e.Date, Time = e.Time, Kind = e.Kind, Title = e.Title, Text = e.Text, Link = e.Link }).ToList();
    }
}
