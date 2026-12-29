using System.Security.Claims;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BeerHere.Endpoints;

/// <summary>Sign-in through an external provider (Google), and delivery of profile pictures.</summary>
public static class AccountEndpoints
{
    public const string GoogleScheme = "Google";

    public static void MapAccountEndpoints(this WebApplication app)
    {
        // Starts the Google sign-in. A POST with the antiforgery token that the login page includes.
        app.MapPost("/auth/external/google", (SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
        {
            var callback = "/auth/external/callback";
            if (SafeLocalUrl(returnUrl) is { } local) callback += "?returnUrl=" + Uri.EscapeDataString(local);

            var properties = signInManager.ConfigureExternalAuthenticationProperties(GoogleScheme, callback);
            return Results.Challenge(properties, [GoogleScheme]);
        });

        // Google sends the person back here.
        app.MapGet("/auth/external/callback", async (
            HttpContext http,
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            string? returnUrl) =>
        {
            var target = SafeLocalUrl(returnUrl) ?? "/";
            var info = await signInManager.GetExternalLoginInfoAsync();
            if (info is null) return Results.LocalRedirect("/login?error=external");

            var result = await signInManager.ExternalLoginSignInAsync(
                info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: true);
            if (result.Succeeded)
            {
                await http.SignOutAsync(IdentityConstants.ExternalScheme);
                return Results.LocalRedirect(target);
            }
            if (result.IsLockedOut) return Results.LocalRedirect("/login?error=locked");

            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrWhiteSpace(email)) return Results.LocalRedirect("/login?error=noemail");

            // An account with this address already exists and was made with a password. That address was never
            // verified, so it is NOT linked automatically: otherwise whoever created it first could keep access.
            if (await userManager.FindByEmailAsync(email) is not null)
                return Results.LocalRedirect("/login?error=email-exists");

            // New person: ask for display name and date of birth (the 18+ rule) before the account is created.
            var next = "/auth/complete" + (target == "/" ? "" : "?returnUrl=" + Uri.EscapeDataString(target));
            return Results.LocalRedirect(next);
        });

        // Profile pictures. Only for signed-in users, and cached per version (the ?v= value changes with each new picture).
        app.MapGet("/avatars/{id:guid}", async (Guid id, long? v, IAvatarRepository avatars, HttpContext http) =>
        {
            var avatar = await avatars.GetAsync(new UserId(id));
            if (avatar is null) return Results.NotFound();

            http.Response.Headers.CacheControl = v is null ? "private, max-age=300" : "private, max-age=31536000, immutable";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.File(avatar.Data, avatar.ContentType);
        }).RequireAuthorization();

        // Check-in photos. Only people who were at that ping (and the one who took it) may see one; never cached in shared caches.
        app.MapGet("/stamp-photos/{id:guid}", async (Guid id, ClaimsPrincipal user, BeerHere.Application.Stamps.StampService stamps, HttpContext http) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            var photo = await stamps.GetPhotoAsync(new UserId(me), id);
            if (photo is null) return Results.NotFound();

            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.File(photo.Data, photo.ContentType, enableRangeProcessing: photo.IsVideo);
        }).RequireAuthorization();
            
        // The small preview of a check-in photo (same visibility rules as the photo itself).
        app.MapGet("/stamp-photos/{id:guid}/thumb", async (Guid id, ClaimsPrincipal user, BeerHere.Application.Stamps.StampService stamps, HttpContext http) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            var thumb = await stamps.GetThumbnailAsync(new UserId(me), id);
            if (thumb is null) return Results.NotFound();

            http.Response.Headers.CacheControl = "private, max-age=604800, immutable";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.File(thumb, "image/jpeg");
        }).RequireAuthorization();

        // The browser sends a small preview right after a check-in (the photo itself is already saved by then).
        app.MapPost("/checkin/{pingId:guid}/thumb", async (Guid pingId, ClaimsPrincipal user, HttpRequest request,
            BeerHere.Application.Stamps.StampService stamps, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            if (request.Headers["X-Requested-With"] != "beerhere") return Results.BadRequest(new { error = "Ogiltig förfrågan." });

            const int limit = BeerHere.Domain.Badges.StampPhoto.MaxThumbBytes + 1;
            using var buffer = new MemoryStream();
            var chunk = new byte[8 * 1024];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limit) return Results.BadRequest(new { error = "Förhandsbilden är för stor." });
            }

            try
            {
                await stamps.SetThumbnailAsync(new UserId(me), new BeerHere.Domain.Pings.PingId(pingId), buffer.ToArray(), ct);
                return Results.Ok(new { ok = true });
            }
            catch (BeerHere.Domain.SharedKernel.DomainException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization();

        // "Add to calendar": an .ics file for a ping the user takes part in or has been sent.
        app.MapGet("/pings/{id:guid}/calendar.ics", async (Guid id, ClaimsPrincipal user, BeerHere.Application.Pings.PingService pings) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            try
            {
                var entry = await pings.GetCalendarEntryAsync(new UserId(me), new BeerHere.Domain.Pings.PingId(id));
                return Results.Text(CalendarFile(entry), "text/calendar; charset=utf-8");
            }
            catch (BeerHere.Domain.SharedKernel.DomainException)
            {
                return Results.NotFound();
            }
        }).RequireAuthorization();

        // Check-in upload: the photo or short film comes from the browser as the raw request body (too big for the live connection).
        // The custom header makes it impossible to send from another site's page without the browser's cross-origin check.
        app.MapPost("/checkin/{pingId:guid}", async (Guid pingId, ClaimsPrincipal user, HttpRequest request,
            BeerHere.Application.Stamps.StampService stamps, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            if (request.Headers["X-Requested-With"] != "beerhere") return Results.BadRequest(new { error = "Ogiltig förfrågan." });

            const int limit = BeerHere.Domain.Badges.StampPhoto.MaxVideoBytes + 1;
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limit) return Results.BadRequest(new { error = "Filen är för stor. Testa igen med en kortare film." });
            }

            try
            {
                await stamps.CheckInAsync(new UserId(me), new BeerHere.Domain.Pings.PingId(pingId), buffer.ToArray(), ct);
                return Results.Ok(new { ok = true });
            }
            catch (BeerHere.Domain.SharedKernel.DomainException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization();

        // Check-in at the bar the phone is at (no ping): the photo or film is the body, the position and the bar are in the query.
        app.MapPost("/checkin/here", async (string barId, double lat, double lon, bool? picked, ClaimsPrincipal user, HttpRequest request,
            BeerHere.Application.Stamps.StampService stamps, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            if (request.Headers["X-Requested-With"] != "beerhere") return Results.BadRequest(new { error = "Ogiltig förfrågan." });

            const int limit = BeerHere.Domain.Badges.StampPhoto.MaxVideoBytes + 1;
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limit) return Results.BadRequest(new { error = "Filen är för stor. Testa igen med en kortare film." });
            }

            try
            {
                var where = new BeerHere.Domain.SharedKernel.GeoPosition(lat, lon);
                var visit = picked == true
                    ? await stamps.CheckInPickedAsync(new UserId(me), barId, where, buffer.ToArray(), ct)   // no position from the phone: the bar was picked from a search
                    : await stamps.CheckInHereAsync(new UserId(me), barId, where, buffer.ToArray(), ct);
                return Results.Ok(new { ok = true, id = visit });
            }
            catch (BeerHere.Domain.SharedKernel.DomainException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization();

        // "Split the G": a photo of the pint plus where the G and the beer line are (as shares of the photo's height).
        app.MapPost("/splitg", async (ClaimsPrincipal user, HttpRequest request, BeerHere.Application.Stout.StoutService stout, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            if (request.Headers["X-Requested-With"] != "beerhere") return Results.BadRequest(new { error = "Ogiltig förfrågan." });

            var q = request.Query;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            bool Num(string key, out double v) => double.TryParse(q[key], System.Globalization.NumberStyles.Float, inv, out v);
            if (!Num("top", out var top) || !Num("bottom", out var bottom) || !Num("line", out var line)) return Results.BadRequest(new { error = "Markera G:et och ölen först." });
            Num("lat", out var lat);
            Num("lon", out var lon);
            double? ulat = Num("ulat", out var ul) ? ul : null, ulon = Num("ulon", out var uo) ? uo : null;

            const int limit = BeerHere.Domain.Stout.GSplit.MaxPhotoBytes + 1;
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limit) return Results.BadRequest(new { error = "Bilden blev lite för stor. Testa ta en ny." });
            }

            try
            {
                var result = await stout.SubmitAsync(new UserId(me), q["bar"].ToString(), q["name"].ToString(), lat, lon, buffer.ToArray(), top, bottom, line, ulat, ulon, ct);
                return Results.Ok(result);
            }
            catch (BeerHere.Domain.SharedKernel.DomainException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        }).RequireAuthorization();

        app.MapPost("/splitg/duel/{id:guid}", async (Guid id, ClaimsPrincipal user, HttpRequest request, BeerHere.Application.Stout.StoutService stout, CancellationToken ct) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            if (request.Headers["X-Requested-With"] != "beerhere") return Results.BadRequest(new { error = "Ogiltig förfrågan." });

            var q = request.Query;
            bool Num(string key, out double v) => double.TryParse(q[key], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
            if (!Num("top", out var top) || !Num("bottom", out var bottom) || !Num("line", out var line)) return Results.BadRequest(new { error = "Markera G:et och ölen först." });

            const int limit = BeerHere.Domain.Stout.GSplit.MaxPhotoBytes + 1;
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > limit) return Results.BadRequest(new { error = "Bilden blev lite för stor. Testa ta en ny." });
            }

            try { return Results.Ok(await stout.SubmitDuelAsync(new UserId(me), id, buffer.ToArray(), top, bottom, line, ct)); }
            catch (BeerHere.Domain.SharedKernel.DomainException ex) { return Results.BadRequest(new { error = ex.Message }); }
        }).RequireAuthorization();

        app.MapGet("/splitg-photos/{id:guid}", async (Guid id, ClaimsPrincipal user, BeerHere.Application.Stout.StoutService stout, HttpContext http) =>
        {
            if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var me)) return Results.Unauthorized();
            var photo = await stout.GetPhotoAsync(new UserId(me), id);
            if (photo is null) return Results.NotFound();

            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.File(photo, "image/jpeg");
        }).RequireAuthorization();
    }

    internal static string CalendarFile(BeerHere.Application.Pings.CalendarEntry e)
    {
        static string Esc(string? s) => (s ?? "").Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
        static string Utc(DateTimeOffset d) => d.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        return string.Join("\r\n",
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//BeerHere//Ping//SV",
            "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT",
            $"UID:{e.PingId}@beerhere",
            $"DTSTAMP:{Utc(DateTimeOffset.UtcNow)}",
            $"DTSTART:{Utc(e.Start)}",
            $"DTEND:{Utc(e.End)}",
            $"SUMMARY:{Esc(e.Title)}",
            $"LOCATION:{Esc(e.Location)}",
            $"DESCRIPTION:{Esc(e.Description)}",
            "END:VEVENT",
            "END:VCALENDAR") + "\r\n";
    }

    /// <summary>Only paths on this site, never another address (prevents open redirects).</summary>
    public static string? SafeLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\") ? url : null;
}
