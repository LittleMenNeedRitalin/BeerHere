using System.Security.Claims;
using System.Threading.RateLimiting;
using Lykke.Web;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LykkeStore>();
builder.Services.AddSingleton<PreviewDraft>();
builder.Services.AddSingleton<ImageStore>();
builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Admin");
    o.Conventions.AllowAnonymousToPage("/Admin/Login");
});

// Login cookies must survive a restart, so the keys live in the data folder (in Docker /data/keys).
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keys)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keys)).SetApplicationName("lykke-web");

builder.Services.AddAuthentication(Admin.Scheme).AddCookie(Admin.Scheme, o =>
{
    o.Cookie.Name = "lykke_admin";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;   // https behind the proxy, plain http when developing
    o.LoginPath = "/admin/login";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});
builder.Services.AddAuthorization();

// Few tries per minute per address, so the admin password cannot be guessed.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseForwardedHeaders();

// A proposal, not the bar's official site: keep it out of search engines.
app.Use(async (http, next) =>
{
    http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    if (http.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase))
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
        http.Response.Headers["X-Frame-Options"] = "DENY";
    }
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();

// The theme loads its own scripts from the site's root path; they live on the bar's CDN.
var scripts = (app.Configuration["Site:ScriptsBase"] is { Length: > 0 } s ? s : "https://static1.squarespace.com/static/vta/5c5a519771c10ba3470d8101/scripts/").TrimEnd('/') + "/";
app.MapGet("/scripts/{**rest}", (string rest) => Results.Redirect(scripts + rest));
// Visitor statistics and pop-ups of the hosting service: not needed here.
app.MapGet("/api/census/{**rest}", () => Results.NoContent());
app.MapMethods("/api/census/{**rest}", ["POST"], () => Results.NoContent());
app.MapGet("/api/popup-overlay/{**rest}", () => Results.NoContent());

// The pictures the staff have uploaded. Only names we made ourselves are served, with a fixed content type.
app.MapGet("/uploads/{name}", (string name, ImageStore images) =>
{
    var path = images.PathFor(name);
    return path is not null && File.Exists(path) ? Results.File(path, ImageStore.ContentType(name)) : Results.NotFound();
}).AllowAnonymous();

app.MapRazorPages();

// Everything we have not copied (shop, jobs, ...) goes to the bar's real site.
app.MapFallback((HttpContext http) => Results.Redirect("https://www.lykkenytorget.se" + http.Request.Path + http.Request.QueryString));

app.Run();

public partial class Program;
