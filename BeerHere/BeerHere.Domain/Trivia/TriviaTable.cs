using System.Text.Json;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Trivia;

public enum TriviaTableStatus { Lobby, Playing, Finished, Cancelled }

/// <summary>
/// A table where friends play Trivia. It starts as a lobby (the host has invited friends, who say yes or no), and when the host starts it the game itself
/// (<see cref="TriviaGame"/>) is kept here as JSON and updated after every move.
/// </summary>
public sealed class TriviaTable
{
    /// <summary>A lobby nobody starts is dropped after this time.</summary>
    public static readonly TimeSpan LobbyLifetime = TimeSpan.FromHours(6);

    private TriviaTable() { }

    public Guid Id { get; private set; }
    public UserId HostId { get; private set; }
    public TriviaTableStatus Status { get; private set; }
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

    public static TriviaTable Open(UserId host, IReadOnlyCollection<UserId> friends, DateTimeOffset now)
    {
        var guests = friends.Distinct().Where(f => f != host).ToList();
        if (guests.Count is < 1 or > TriviaGame.MaxPlayers - 1) throw new DomainException($"Bjud in mellan 1 och {TriviaGame.MaxPlayers - 1} vänner.");
        return new TriviaTable { Id = Guid.NewGuid(), HostId = host, Status = TriviaTableStatus.Lobby, CreatedAt = now, UpdatedAt = now, InvitedIds = Join([host, .. guests]), JoinedIds = Join([host]) };
    }

    public bool Involves(UserId user) => Invited.Contains(user);

    public bool IsExpired(DateTimeOffset now) => Status == TriviaTableStatus.Lobby && now - CreatedAt > LobbyLifetime;

    public void Join(UserId user, DateTimeOffset now)
    {
        if (Status != TriviaTableStatus.Lobby) throw new DomainException("Bordet har redan börjat eller stängts.");
        if (!Invited.Contains(user)) throw new DomainException("Du är inte inbjuden.");
        if (Joined.Contains(user)) return;
        JoinedIds = Join([.. Joined, user]);
        UpdatedAt = now;
    }

    /// <summary>A guest says no (the host cancelling closes the table instead).</summary>
    public void Leave(UserId user, DateTimeOffset now)
    {
        if (Status != TriviaTableStatus.Lobby) throw new DomainException("Bordet har redan börjat.");
        if (user == HostId) { Status = TriviaTableStatus.Cancelled; UpdatedAt = now; return; }
        InvitedIds = Join(Invited.Where(i => i != user));
        JoinedIds = Join(Joined.Where(i => i != user));
        UpdatedAt = now;
    }

    /// <summary>The questions this table has had, so the next game with the same people can skip them.</summary>
    public IReadOnlyList<string> SeenQuestions() => GameJson is null ? [] : Game().Asked;

    public void Start(UserId by, Random random, DateTimeOffset now, int level = -1, IEnumerable<string>? seen = null, IEnumerable<string>? recent = null)
    {
        if (by != HostId) throw new DomainException("Det är värden som startar spelet.");
        if (Status != TriviaTableStatus.Lobby) throw new DomainException("Spelet har redan startat.");
        var players = Joined.Select(u => u.Value).ToList();
        if (players.Count < TriviaGame.MinPlayers) throw new DomainException("Det måste vara minst två som är med.");
        Save(TriviaGame.Start(players, random, level, seen, recent), now);
        Status = TriviaTableStatus.Playing;
    }

    public void Cancel(UserId by, DateTimeOffset now)
    {
        if (by != HostId) throw new DomainException("Det är värden som stänger bordet.");
        if (Status is TriviaTableStatus.Finished or TriviaTableStatus.Cancelled) return;
        Status = TriviaTableStatus.Cancelled;
        UpdatedAt = now;
    }

    public TriviaGame Game() => GameJson is null ? throw new DomainException("Spelet har inte startat.") : JsonSerializer.Deserialize<TriviaGame>(GameJson)!;

    /// <summary>Saves the game after a move; the table is finished when the game is.</summary>
    public void Save(TriviaGame game, DateTimeOffset now)
    {
        GameJson = JsonSerializer.Serialize(game);
        UpdatedAt = now;
        if (game.Phase == TriviaPhase.Finished) Status = TriviaTableStatus.Finished;
    }
}

public interface ITriviaTableRepository
{
    Task AddAsync(TriviaTable table, CancellationToken ct = default);
    Task<TriviaTable?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<TriviaTable>> ListForUserAsync(UserId user, int take, CancellationToken ct = default);
}
