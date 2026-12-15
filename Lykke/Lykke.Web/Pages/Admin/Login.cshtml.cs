using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Lykke.Web.Pages.Admin;

[EnableRateLimiting("login")]
public sealed class LoginModel(LykkeStore store) : PageModel
{
    [BindProperty] public string? Key { get; set; }
    public string? Error { get; private set; }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? RedirectToPage("Index") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!store.CanEdit) { Error = "Redigering är inte påslagen ännu."; return Page(); }
        if (!store.KeyMatches(Key)) { Error = "Fel lösenord."; return Page(); }
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "lykke-admin")], Lykke.Web.Admin.Scheme);
        await HttpContext.SignInAsync(Lykke.Web.Admin.Scheme, new ClaimsPrincipal(identity));
        return RedirectToPage("Index");
    }
}
