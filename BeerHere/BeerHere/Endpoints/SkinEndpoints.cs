using BeerHere.Application.Items;

namespace BeerHere.Endpoints;

/// <summary>The small pictures of the weapon skins. They are fetched once from the open list and kept, then served from here.</summary>
public static class SkinEndpoints
{
    public static void MapSkinEndpoints(this WebApplication app)
    {
        app.MapGet("/skins/{file}", async (string file, HttpContext http, ISkinCatalog catalog, CancellationToken ct) =>
        {
            if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            var picture = await catalog.GetPictureAsync(file[..^4], ct);
            if (picture is null) return Results.NotFound();

            http.Response.Headers.CacheControl = "private, max-age=2592000, immutable";   // a picture never changes
            return Results.File(picture.Data, picture.ContentType);
        }).RequireAuthorization();
    }
}
