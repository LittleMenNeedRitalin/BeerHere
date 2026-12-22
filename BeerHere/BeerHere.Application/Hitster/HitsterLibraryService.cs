using BeerHere.Domain.Hitster;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Application.Hitster;

/// <summary>One song in the admin list: where it comes from, and the Spotify track it plays from (if any).</summary>
public sealed record HitsterLibraryRow(string Key, string Artist, string Title, int Year, string? SpotifyId, bool Custom);

/// <summary>The owner's way of adding Spotify links to the song list of Hitster, and songs of their own. Only super admins.</summary>
/// <summary>What the finder linked in one go, and how it is going.</summary>
public sealed record SpotifyLinked(string Key, string Artist, string Title, string MatchedTitle, string MatchedArtist, string Album, int? Year, string SpotifyId);
public sealed record HitsterAutoLinkResult(bool Configured, IReadOnlyList<SpotifyLinked> Linked, IReadOnlyList<string> Tried, int Remaining, string? Stopped);

public sealed class HitsterLibraryService(IHitsterTrackRepository tracks, IUserRepository users, IUnitOfWork unitOfWork, ISpotifyTrackFinder finder)
{
    public bool SpotifyConfigured => finder.Configured;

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

    /// <summary>
    /// Looks up the songs without a link on Spotify, <paramref name="batch"/> at a time, and links the ones that are clearly the original recording.
    /// A song that already has a link is never touched. <paramref name="alreadyTried"/> are the songs earlier rounds found nothing for.
    /// </summary>
    public async Task<HitsterAutoLinkResult> AutoLinkAsync(UserId admin, IReadOnlyCollection<string> alreadyTried, int batch = 25, CancellationToken ct = default)
    {
        await RequireAdminAsync(admin, ct);
        if (!finder.Configured) return new HitsterAutoLinkResult(false, [], [], 0, "Spotify-nycklar saknas på servern.");
        var tried = alreadyTried.ToHashSet();
        var todo = HitsterLibrary.Cards(await tracks.ListAsync(ct)).Where(c => c.SpotifyId is null && !tried.Contains(c.Key)).ToList();
        var linked = new List<SpotifyLinked>();
        string? stopped = null;
        var done = 0;
        foreach (var card in todo.Take(Math.Clamp(batch, 1, 100)))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var found = SpotifyMatching.Pick(card.Artist, card.Title, await finder.SearchAsync(card.Artist, card.Title, ct));
                tried.Add(card.Key);
                done++;
                if (found is null) continue;
                var track = await tracks.GetAsync(card.Key, ct);
                if (track is not null) track.SetSpotify(found.Id);
                else await tracks.AddAsync(HitsterTrack.ForCatalogSong(card.Key, found.Id), ct);
                linked.Add(new SpotifyLinked(card.Key, card.Artist, card.Title, found.Name, string.Join(", ", found.Artists), found.Album, found.Year, found.Id));
            }
            catch (SpotifyBusyException ex) { stopped = $"Spotify ber oss vänta{(ex.RetryAfter > TimeSpan.Zero ? $" i {Math.Ceiling(ex.RetryAfter.TotalSeconds)} sekunder" : "")}. Försök igen strax."; break; }
            catch (SpotifyUnavailableException ex) { stopped = ex.Message; break; }
        }
        await unitOfWork.SaveChangesAsync(ct);
        return new HitsterAutoLinkResult(true, linked, tried.ToList(), todo.Count - done, stopped);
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
