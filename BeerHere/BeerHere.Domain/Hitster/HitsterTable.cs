using System.Text.Json;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Hitster;

public enum HitsterTableStatus { Lobby, Playing, Finished, Cancelled }

/// <summary>
/// A table where friends play Hitster. It starts as a lobby (the host has invited friends, who say yes or no), and when the host starts it the game itself
/// (<see cref="HitsterGame"/>) is kept here as JSON and updated after every move.
/// </summary>
public sealed class HitsterTable
{
    /// <summary>A lobby nobody starts is dropped after this time.</summary>
    public static readonly TimeSpan LobbyLifetime = TimeSpan.FromHours(6);

    private HitsterTable() { }

    public Guid Id { get; private set; }
    public UserId HostId { get; private set; }
    public HitsterTableStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Everyone who was asked (and the host), as ids separated by commas. <see cref="Joined"/> are the ones who said yes.</summary>
    public string InvitedIds { get; private set; } = "";
    public string JoinedIds { get; private set; } = "";
    public string? GameJson { get; private set; }

    public IReadOnlyList<UserId> Invited => Split(InvitedIds);
    public IReadOnlyList<UserId> Joined => Split(JoinedIds);

    private static List<UserId> Split(string ids) => ids.Length == 0 ? [] : ids.Split(',').Select(s => new UserId(Guid.Parse(s))).ToList();
    private static string Join(IEnumerable<UserId> ids) => string.Join(',', ids.Select(i => i.Value));

    public static HitsterTable Open(UserId host, IReadOnlyCollection<UserId> friends, DateTimeOffset now)
    {
        var guests = friends.Distinct().Where(f => f != host).ToList();
        if (guests.Count is < 1 or > HitsterGame.MaxPlayers - 1) throw new DomainException($"Bjud in mellan 1 och {HitsterGame.MaxPlayers - 1} vänner.");
        return new HitsterTable { Id = Guid.NewGuid(), HostId = host, Status = HitsterTableStatus.Lobby, CreatedAt = now, UpdatedAt = now, InvitedIds = Join([host, .. guests]), JoinedIds = Join([host]) };
    }

    public bool Involves(UserId user) => Invited.Contains(user);

    public bool IsExpired(DateTimeOffset now) => Status == HitsterTableStatus.Lobby && now - CreatedAt > LobbyLifetime;

    public void Join(UserId user, DateTimeOffset now)
    {
        if (Status != HitsterTableStatus.Lobby) throw new DomainException("Spelet har redan börjat eller stängts.");
        if (!Invited.Contains(user)) throw new DomainException("Du är inte inbjuden.");
        if (Joined.Contains(user)) return;
        JoinedIds = Join([.. Joined, user]);
        UpdatedAt = now;
    }

    /// <summary>A guest says no (the host cancelling closes the table instead).</summary>
    public void Leave(UserId user, DateTimeOffset now)
    {
        if (Status != HitsterTableStatus.Lobby) throw new DomainException("Spelet har redan börjat.");
        if (user == HostId) { Status = HitsterTableStatus.Cancelled; UpdatedAt = now; return; }
        InvitedIds = Join(Invited.Where(i => i != user));
        JoinedIds = Join(Joined.Where(i => i != user));
        UpdatedAt = now;
    }

    /// <summary>Starts the game with the songs given. The host plays the music to begin with.</summary>
    public void Start(UserId by, IReadOnlyList<HitsterCard> songs, Random random, DateTimeOffset now)
    {
        if (by != HostId) throw new DomainException("Det är värden som startar spelet.");
        if (Status != HitsterTableStatus.Lobby) throw new DomainException("Spelet har redan startat.");
        var players = Joined.Select(u => u.Value).ToList();
        if (players.Count < HitsterGame.MinPlayers) throw new DomainException("Det måste vara minst två som är med.");
        Save(HitsterGame.Start(players, songs, players.IndexOf(HostId.Value), random), now);
        Status = HitsterTableStatus.Playing;
    }

    public void Cancel(UserId by, DateTimeOffset now)
    {
        if (by != HostId) throw new DomainException("Det är värden som stänger spelet.");
        if (Status is HitsterTableStatus.Finished or HitsterTableStatus.Cancelled) return;
        Status = HitsterTableStatus.Cancelled;
        UpdatedAt = now;
    }

    public HitsterGame Game() => GameJson is null ? throw new DomainException("Spelet har inte startat.") : JsonSerializer.Deserialize<HitsterGame>(GameJson)!;

    /// <summary>Saves the game after a move; the table is finished when the game is.</summary>
    public void Save(HitsterGame game, DateTimeOffset now)
    {
        GameJson = JsonSerializer.Serialize(game);
        UpdatedAt = now;
        if (game.Phase == HitsterPhase.Finished) Status = HitsterTableStatus.Finished;
    }
}

public interface IHitsterTableRepository
{
    Task AddAsync(HitsterTable table, CancellationToken ct = default);
    Task<HitsterTable?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<HitsterTable>> ListForUserAsync(UserId user, int take, CancellationToken ct = default);
}

/// <summary>
/// What the admin has added to the catalog: a Spotify track for a song of the built-in list (<see cref="Custom"/> false, the artist, title and year are then
/// the catalog's), or a song of their own (<see cref="Custom"/> true, with artist, title and year given here).
/// </summary>
public sealed class HitsterTrack
{
    private HitsterTrack() { }

    public string Key { get; private set; } = "";
    public string? SpotifyId { get; private set; }
    public bool Custom { get; private set; }
    public string Artist { get; private set; } = "";
    public string Title { get; private set; } = "";
    public int Year { get; private set; }

    public static HitsterTrack ForCatalogSong(string key, string spotifyId) => new() { Key = key, SpotifyId = spotifyId };

    public static HitsterTrack Own(string artist, string title, int year, string? spotifyId)
    {
        artist = artist.Trim(); title = title.Trim();
        if (artist.Length is 0 or > 100 || title.Length is 0 or > 120) throw new DomainException("Skriv artist och titel.");
        if (year is < 1900 or > 2100) throw new DomainException("Det ser inte ut som ett årtal.");
        return new HitsterTrack { Key = "own:" + Guid.NewGuid().ToString("N"), Artist = artist, Title = title, Year = year, SpotifyId = spotifyId, Custom = true };
    }

    public void SetSpotify(string? spotifyId) => SpotifyId = spotifyId;
}

public interface IHitsterTrackRepository
{
    Task<IReadOnlyList<HitsterTrack>> ListAsync(CancellationToken ct = default);
    Task<HitsterTrack?> GetAsync(string key, CancellationToken ct = default);
    Task AddAsync(HitsterTrack track, CancellationToken ct = default);
    void Remove(HitsterTrack track);
}

/// <summary>Takes a Spotify track id out of a pasted link (open.spotify.com/track/..., spotify:track:...) or a bare id. Null if it is neither.</summary>
public static class SpotifyLink
{
    public static string? ParseTrack(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(t, @"(?:track[/:])([A-Za-z0-9]{22})");
        if (m.Success) return m.Groups[1].Value;
        return System.Text.RegularExpressions.Regex.IsMatch(t, "^[A-Za-z0-9]{22}$") ? t : null;
    }
}
