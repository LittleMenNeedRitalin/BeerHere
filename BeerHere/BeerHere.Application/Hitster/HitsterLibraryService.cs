using BeerHere.Domain.Hitster;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Hitster;

/// <summary>One song in the admin list: where it comes from, and the Spotify track it plays from (if any).</summary>
public sealed record HitsterLibraryRow(string Key, string Artist, string Title, int Year, string? SpotifyId, bool Custom);

/// <summary>The owner's way of adding Spotify links to the song list of Hitster, and songs of their own. Only super admins.</summary>
public sealed class HitsterLibraryService(IHitsterTrackRepository tracks, IUserRepository users, IUnitOfWork unitOfWork)
{
    private async Task RequireAdminAsync(UserId admin, CancellationToken ct)
    {
        if (await users.GetAsync(admin, ct) is not { IsSuperAdmin: true }) throw new DomainException("Det här är bara för appens ägare.");
    }

    public async Task<IReadOnlyList<HitsterLibraryRow>> ListAsync(UserId admin, CancellationToken ct = default)
    {
        await RequireAdminAsync(admin, ct);
        return HitsterLibrary.Cards(await tracks.ListAsync(ct))
            .Select(c => new HitsterLibraryRow(c.Key, c.Artist, c.Title, c.Year, c.SpotifyId, c.Key.StartsWith("own:"))).ToList();
    }

    /// <summary>Sets (or, with an empty link, removes) the Spotify track of a song. The link can be pasted as it is.</summary>
    public async Task SetLinkAsync(UserId admin, string key, string? link, CancellationToken ct = default)
    {
        await RequireAdminAsync(admin, ct);
        var id = string.IsNullOrWhiteSpace(link) ? null : SpotifyLink.ParseTrack(link) ?? throw new DomainException("Det där ser inte ut som en Spotify-länk till en låt.");
        var track = await tracks.GetAsync(key, ct);
        if (track is not null) track.SetSpotify(id);
        else if (id is not null)
        {
            if (HitsterCatalog.All.All(s => s.Key != key)) throw new DomainException("Vi hittar inte låten.");
            await tracks.AddAsync(HitsterTrack.ForCatalogSong(key, id), ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task AddOwnAsync(UserId admin, string artist, string title, int year, string? link, CancellationToken ct = default)
    {
        await RequireAdminAsync(admin, ct);
        var id = string.IsNullOrWhiteSpace(link) ? null : SpotifyLink.ParseTrack(link) ?? throw new DomainException("Det där ser inte ut som en Spotify-länk till en låt.");
        await tracks.AddAsync(HitsterTrack.Own(artist, title, year, id), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveOwnAsync(UserId admin, string key, CancellationToken ct = default)
    {
        await RequireAdminAsync(admin, ct);
        if (await tracks.GetAsync(key, ct) is { Custom: true } track) { tracks.Remove(track); await unitOfWork.SaveChangesAsync(ct); }
    }
}
