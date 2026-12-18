using BeerHere.Application;
using BeerHere.Components;
using BeerHere.Endpoints;
using BeerHere.Infrastructure;
using BeerHere.Infrastructure.Identity;
using BeerHere.Infrastructure.Persistence;
using BeerHere.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Keeps the latest warnings and errors in memory for the owner's overview (/admin/oversikt).
var recentLogs = new BeerHere.Infrastructure.Operations.RecentLogs();
builder.Logging.AddProvider(recentLogs);
builder.Services.AddSingleton(recentLogs);

var razor = builder.Services.AddRazorComponents();
razor.AddInteractiveServerComponents(o =>
    {
        // Phones lose the connection when the screen locks or the network changes. Keep each session alive
        // for a while so the person comes back to where they were instead of a blank page.
        o.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10);
        o.DisconnectedCircuitMaxRetained = 200;
    })
    .AddHubOptions(o =>
    {
        o.KeepAliveInterval = TimeSpan.FromSeconds(15);
        o.ClientTimeoutInterval = TimeSpan.FromSeconds(60);
        o.MaximumReceiveMessageSize = 256 * 1024;   // room for a resized profile picture
    });
razor.AddInteractiveWebAssemblyComponents();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// In a container the default key folder is thrown away on every restart, which would log everyone out.
// DataProtection:KeysPath points at a persistent folder (the Docker image sets /data/keys).
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath)).SetApplicationName("BeerHere");

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<UnreadState>();
builder.Services.AddSingleton<ServiceRunner>();
builder.Services.AddSingleton<Loc>();
builder.Services.AddSingleton<BeerHere.Quiz.QuizLibrary>();
builder.Services.AddSingleton<BeerHere.Quiz.VenueLibrary>();
builder.Services.AddSingleton<BeerHere.Quiz.QuizHistory>();
builder.Services.AddSingleton<BeerHere.Quiz.QuizAssistant>();
builder.Services.AddSingleton<BeerHere.Quiz.QuizHub>();
builder.Services.AddScoped<BeerHere.Quiz.QuizRoles>();
builder.Services.AddScoped<PresenceState>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, PresenceCircuitHandler>();
var authentication = builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme);
authentication.AddIdentityCookies(o =>
{
    o.ApplicationCookie?.Configure(c =>
    {
        c.LoginPath = "/login";
        c.Cookie.HttpOnly = true;
        c.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        c.Cookie.SameSite = SameSiteMode.Lax;
        c.SlidingExpiration = true;
        c.ExpireTimeSpan = TimeSpan.FromDays(30);
    });
});

// "Continue with Google" is shown only when a client id and secret are configured (Authentication:Google:*).
var google = builder.Configuration.GetSection("Authentication:Google");
if (!string.IsNullOrWhiteSpace(google["ClientId"]) && !string.IsNullOrWhiteSpace(google["ClientSecret"]))
{
    authentication.AddGoogle(AccountEndpoints.GoogleScheme, o =>
    {
        o.ClientId = google["ClientId"]!;
        o.ClientSecret = google["ClientSecret"]!;
        o.SignInScheme = IdentityConstants.ExternalScheme;
        o.Scope.Add("email");
        o.Scope.Add("profile");
    });
}
builder.Services.AddAuthorization();

// The app runs behind Caddy (deploy/docker-compose.yml) and is only reachable inside the Docker network,
// so the client address and https scheme that Caddy passes on can be trusted (one hop only).
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
	o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
	o.ForwardLimit = 1;
	o.KnownIPNetworks.Clear();
	o.KnownProxies.Clear();
});

// Limits per client address: tight for sign-in/registration (on top of the lockout per account), moderate for uploads,
// generous for everything else (only against flooding).
builder.Services.AddRateLimiter(o =>
{
	o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
	o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
		PartitionedRateLimiter.Create<HttpContext, string>(http =>
		{
			var path = http.Request.Path;
			var isAuth = HttpMethods.IsPost(http.Request.Method) &&
				(path.StartsWithSegments("/login") || path.StartsWithSegments("/register") || path.StartsWithSegments("/auth") || path.StartsWithSegments("/Account"));
			return isAuth
				? RateLimitPartition.GetFixedWindowLimiter("auth:" + ClientIp(http), _ => new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })
				: RateLimitPartition.GetNoLimiter("-");
		}),
		PartitionedRateLimiter.Create<HttpContext, string>(http =>
			HttpMethods.IsPost(http.Request.Method) && http.Request.Path.StartsWithSegments("/checkin")
				? RateLimitPartition.GetFixedWindowLimiter("upload:" + ClientIp(http), _ => new() { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) })
				: RateLimitPartition.GetNoLimiter("-")),
		PartitionedRateLimiter.Create<HttpContext, string>(http =>
			RateLimitPartition.GetFixedWindowLimiter("all:" + ClientIp(http), _ => new() { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1) })));

	static string ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
});

var app = builder.Build();

app.UseForwardedHeaders();

// Apply database migrations at start-up (default on). Fine for a single instance with SQLite;
// set Database:MigrateOnStartup=false if you run several instances or move to a server database.
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
	headers["X-Frame-Options"] = "DENY";
	// Blazor needs 'wasm-unsafe-eval' for WebAssembly and inline styles; map tiles and pictures may come from other https hosts.
	// Spotify's player script (the quiz) loads a second script from its CDN and evaluates code, so both are allowed. It cannot be limited to the quiz pages:
	// the app moves between pages without loading them again, so the policy of the page that was first opened stays in force.
	headers["Content-Security-Policy"] =
		"default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval' 'wasm-unsafe-eval' https://open.spotify.com https://embed-cdn.spotifycdn.com; frame-src https://open.spotify.com https://www.youtube.com https://www.google.com; style-src 'self' 'unsafe-inline'; " +
		"img-src 'self' data: blob: https:; media-src 'self' blob:; font-src 'self' data:; " +
		"connect-src 'self' wss: https:; worker-src 'self' blob:; frame-ancestors 'none'; " +
		"base-uri 'self'; form-action 'self' https://accounts.google.com; object-src 'none'";
    headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=(self)";   // the camera is used for check-in photos
    await next();
});

// Language: Swedish unless the user has picked English (a cookie set by /language). Only the text language follows it; numbers and dates keep the server's own formatting.
var supportedUi = new[] { new System.Globalization.CultureInfo("sv"), new System.Globalization.CultureInfo("en") };
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(System.Globalization.CultureInfo.CurrentCulture, supportedUi[0]),
    SupportedCultures = [System.Globalization.CultureInfo.CurrentCulture],
    SupportedUICultures = supportedUi,
    RequestCultureProviders = [new Microsoft.AspNetCore.Localization.CookieRequestCultureProvider()],
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// 3D models for the inspect view. They are read straight from a folder, so adding one needs no rebuild.
// Which animations each knife has (written by tools/export-knives.js), and the knives with the game's own animations on them.
app.MapGet("/models/anim-index.json", (IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), "anim-index.json");
    if (!File.Exists(file)) return Results.Json(new { });
    http.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.File(file, "application/json");
}).RequireAuthorization();

// The game's own paint of the weapon skins (written by tools/export-weapons.js --paint): an index by skin name, and the pictures of each paint.
// The game's own weapon sounds (written by tools/export-sounds.js): an index, and the files.
app.MapGet("/models/sound/index.json", (IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), "sounds", "index.json");
    if (!File.Exists(file)) return Results.Json(new { });
    http.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.File(file, "application/json");
}).RequireAuthorization();

app.MapGet("/models/sound/{folder}/{name}", (string folder, string name, IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    if (!System.Text.RegularExpressions.Regex.IsMatch(folder, "^[a-z0-9-]{1,30}$") || !System.Text.RegularExpressions.Regex.IsMatch(name, "^[a-z0-9_]{1,60}\\.(wav|mp3)$")) return Results.NotFound();
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), "sounds", folder, name);
    if (!File.Exists(file)) return Results.NotFound();
    http.Response.Headers.CacheControl = "private, max-age=604800";
    return Results.File(file, name.EndsWith(".mp3", StringComparison.Ordinal) ? "audio/mpeg" : "audio/wav");
}).RequireAuthorization();

app.MapGet("/models/paint/index.json", (IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), "paintkits", "index.json");
    if (!File.Exists(file)) return Results.Json(new { });
    http.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.File(file, "application/json");
}).RequireAuthorization();

app.MapGet("/models/paint/{kit}/{picture}.{ext}", (string kit, string picture, string ext, IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    if (!System.Text.RegularExpressions.Regex.IsMatch(kit, "^[a-z0-9_]{1,80}$") || !System.Text.RegularExpressions.Regex.IsMatch(picture, "^[a-z]{1,30}$") || ext is not ("jpg" or "webp")) return Results.NotFound();
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), "paintkits", kit, picture + "." + ext);
    if (!File.Exists(file)) return Results.NotFound();
    http.Response.Headers.CacheControl = "private, max-age=604800";
    return Results.File(file, ext == "webp" ? "image/webp" : "image/jpeg");
}).RequireAuthorization();

app.MapGet("/models/anim/{slug}.glb",(string slug, IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    if (!System.Text.RegularExpressions.Regex.IsMatch(slug, "^[a-z0-9][a-z0-9-]{0,39}$")) return Results.NotFound();
    var file = Path.Combine(config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models"), slug + ".anim.glb");
    if (!File.Exists(file)) return Results.NotFound();
    http.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.File(file, "model/gltf-binary");
}).RequireAuthorization();

app.MapGet("/models/{slug}.glb", (string slug, IWebHostEnvironment env, IConfiguration config, HttpContext http) =>
{
    if (!System.Text.RegularExpressions.Regex.IsMatch(slug, "^[a-z0-9][a-z0-9-]{0,39}$")) return Results.NotFound();
    var directory = config["Models:Directory"] ?? Path.Combine(env.ContentRootPath, "models");
    var file = Path.Combine(directory, slug + ".glb");
    if (!File.Exists(file)) return Results.NotFound();
    http.Response.Headers.CacheControl = "private, max-age=86400";
    return Results.File(file, "model/gltf-binary");
}).RequireAuthorization();

// The owner downloads a database backup, to keep it somewhere that is not the server. Only the super admin gets it, and only files the backup made.
app.MapGet("/admin/backup/{name}", async (string name, HttpContext http, CancellationToken ct) =>
{
    if (!Guid.TryParse(http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id)) return Results.Unauthorized();
    try
    {
        var opened = await http.RequestServices.GetRequiredService<BeerHere.Infrastructure.Operations.OpsService>()
            .OpenBackupAsync(new BeerHere.Domain.Users.UserId(id), name, ct);
        if (opened is null) return Results.NotFound();
        http.Response.Headers.CacheControl = "no-store";
        return Results.File(opened.Value.Stream, "application/gzip", opened.Value.Name);
    }
    catch (BeerHere.Domain.SharedKernel.DomainException) { return Results.NotFound(); }
}).RequireAuthorization();

// For the host's health check (used by the deployment workflow to verify the new version started).
app.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous();

app.MapGet("/language", (HttpContext http, string? l, string? returnUrl) =>
{
    var lang = l == Loc.English ? Loc.English : Loc.Swedish;
    http.Response.Cookies.Append(
        Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.DefaultCookieName,
        Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.MakeCookieValue(
            new Microsoft.AspNetCore.Localization.RequestCulture(System.Globalization.CultureInfo.CurrentCulture, new System.Globalization.CultureInfo(lang))),
        new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps });
    return Results.LocalRedirect(returnUrl is { Length: > 0 } && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") ? returnUrl : "/");
}).AllowAnonymous();

app.MapPost("/logout", async ([FromServices] SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
{
    await signInManager.SignOutAsync();
    return Results.LocalRedirect("~/login");
});

app.MapAccountEndpoints();
app.MapSkinEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(BeerHere.Client._Imports).Assembly);

app.Run();
