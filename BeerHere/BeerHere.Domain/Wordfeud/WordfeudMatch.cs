using System.Text.Json;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Wordfeud;

public enum WordfeudMatchStatus { Playing, Finished, Cancelled }

/// <summary>A game of word-building between two friends. It starts at once when one asks the other, and goes on, a move at a time, for as long as they like.</summary>
public sealed class WordfeudMatch
{
    /// <summary>A game where nobody has moved for this long is closed, with the one who was waiting as the winner.</summary>
    public static readonly TimeSpan IdleLimit = TimeSpan.FromDays(14);

    private WordfeudMatch() { }

    public Guid Id { get; private set; }
    public UserId PlayerA { get; private set; }
    public UserId PlayerB { get; private set; }
    public WordfeudMatchStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string GameJson { get; private set; } = "";

    public static WordfeudMatch Open(UserId challenger, UserId friend, Random random, DateTimeOffset now)
    {
        if (challenger == friend) throw new DomainException("Välj en vän att spela mot.");
        var game = WordfeudGame.Start(challenger.Value, friend.Value, random);
        return new WordfeudMatch { Id = Guid.NewGuid(), PlayerA = challenger, PlayerB = friend, Status = WordfeudMatchStatus.Playing, CreatedAt = now, UpdatedAt = now, GameJson = JsonSerializer.Serialize(game) };
    }

    public bool Involves(UserId user) => user == PlayerA || user == PlayerB;
    public UserId Opponent(UserId user) => user == PlayerA ? PlayerB : PlayerA;

    public WordfeudGame Game() => JsonSerializer.Deserialize<WordfeudGame>(GameJson)!;

    public void Save(WordfeudGame game, DateTimeOffset now)
    {
        GameJson = JsonSerializer.Serialize(game);
        UpdatedAt = now;
        if (game.Finished) Status = WordfeudMatchStatus.Finished;
    }

    /// <summary>The one who was asked says no thanks, as long as nothing has been played.</summary>
    public void Decline(UserId by, DateTimeOffset now)
    {
        if (by != PlayerB) throw new DomainException("Bara den som blev utmanad kan tacka nej.");
        if (Status != WordfeudMatchStatus.Playing || Game().History.Count > 0) throw new DomainException("Partiet har redan börjat.");
        Status = WordfeudMatchStatus.Cancelled;
        UpdatedAt = now;
    }

    public bool IsIdle(DateTimeOffset now) => Status == WordfeudMatchStatus.Playing && now - UpdatedAt > IdleLimit;
}

public interface IWordfeudMatchRepository
{
    Task AddAsync(WordfeudMatch match, CancellationToken ct = default);
    Task<WordfeudMatch?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<WordfeudMatch>> ListForUserAsync(UserId user, int take, CancellationToken ct = default);
}
