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
    public string? Price { get; set; }
    public string? Age { get; set; }
    public string? More { get; set; }
    /// <summary>The pictures already stored for the event. Each one has a "keep" box: what is left unticked is dropped.</summary>
    public List<string> Images { get; set; } = [];
    /// <summary>New pictures picked in this round.</summary>
    public List<IFormFile> Files { get; set; } = [];
}

public sealed class IndexModel(LykkeStore store, PreviewDraft drafts, ImageStore images, TimeProvider time) : PageModel
{
    [BindProperty] public BannerInput Banner { get; set; } = new();
    [BindProperty] public List<EventInput> Events { get; set; } = [];
    public string? Message { get; private set; }
    public bool IsError { get; private set; }
    private readonly List<string> problems = [];

    public void OnGet() => Load(store.Get());

    public async Task<IActionResult> OnPostAddAsync()
    {
        ModelState.Clear();   // show the values as they are in the model, not the posted ones
        await ApplyUploadsAsync();
        Events.Add(new EventInput { Date = Sweden.Today(time).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Time = "20:00", Kind = "concert" });
        Report(null);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(int index)
    {
        ModelState.Clear();
        if (index >= 0 && index < Events.Count) Events.RemoveAt(index);
        await ApplyUploadsAsync();
        Report(null);
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        ModelState.Clear();
        await ApplyUploadsAsync();
        var wanted = Events.Count;
        var saved = store.Save(ToLive());
        images.Cleanup(saved.Events.SelectMany(e => e.Images ?? []));
        Load(saved);
        var skipped = wanted - saved.Events.Count;
        Report(skipped > 0 ? $"Sparat. {skipped} rad(er) hoppades över: titel och datum måste fyllas i." : "Sparat.", skipped > 0);
        return Page();
    }

    /// <summary>Keeps what is in the form (not saved) and opens the real page with it, in a new tab.</summary>
    public async Task<IActionResult> OnPostPreviewAsync()
    {
        await ApplyUploadsAsync();
        drafts.Set(ToLive());
        return Redirect("/lykke-live?preview=1");
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await HttpContext.SignOutAsync(Lykke.Web.Admin.Scheme);
        return RedirectToPage("Login");
    }

    private async Task ApplyUploadsAsync()
    {
        foreach (var e in Events)
        {
            var kept = (e.Images ?? []).Where(ImageStore.ValidName).Distinct().ToList();
            foreach (var file in e.Files ?? [])
            {
                if (kept.Count >= ImageStore.MaxPerEvent) { problems.Add($"Högst {ImageStore.MaxPerEvent} bilder per post."); break; }
                var (name, error) = await images.SaveAsync(file);
                if (error is not null) problems.Add(error);
                else if (name is not null) kept.Add(name);
            }
            e.Images = kept;
            e.Files = [];
        }
    }

    private LykkeLive ToLive() => new(
        new LykkeBanner(Banner.On, Banner.Text ?? "", Banner.Link ?? ""),
        Events.Select(e => new LykkeEvent(e.Id ?? "", e.Date ?? "", e.Time ?? "", e.Kind ?? "event", e.Title ?? "", e.Text ?? "", e.Link ?? "",
            e.Price ?? "", e.Age ?? "", e.More ?? "", e.Images)).ToList());

    private void Report(string? ok, bool error = false)
    {
        if (problems.Count > 0) { Message = string.Join(" ", ok is null ? problems : [ok, .. problems]); IsError = true; }
        else { Message = ok; IsError = error; }
    }

    private void Load(LykkeLive data)
    {
        Banner = new BannerInput { On = data.Banner.On, Text = data.Banner.Text, Link = data.Banner.Link };
        Events = data.Events.Select(e => new EventInput
        {
            Id = e.Id, Date = e.Date, Time = e.Time, Kind = e.Kind, Title = e.Title, Text = e.Text, Link = e.Link,
            Price = e.Price, Age = e.Age, More = e.More, Images = [.. e.Images ?? []],
        }).ToList();
    }
}
