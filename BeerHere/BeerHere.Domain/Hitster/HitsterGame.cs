using System.Text.Json.Serialization;
using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Hitster;

/// <summary>A song as a card in the game. <see cref="SpotifyId"/> is set when the host's player can play it; otherwise the host searches for it by hand.</summary>
public sealed record HitsterCard(string Key, string Artist, string Title, int Year, string? SpotifyId);

public sealed class HitsterChallenge
{
    public int Seat { get; set; }
    public int Slot { get; set; }
}

/// <summary>What happened to the song that was just played, for showing to everyone.</summary>
public sealed class HitsterResult
{
    public HitsterCard Card { get; set; } = null!;
    public int ActiveSeat { get; set; }
    public int PlacedSlot { get; set; }
    public bool ActiveCorrect { get; set; }
    /// <summary>Who got the card: the player whose turn it was, a challenger, or nobody (null).</summary>
    public int? WinnerSeat { get; set; }
    public bool BonusToken { get; set; }
    public List<HitsterChallenge> Challenges { get; set; } = [];
}

public enum HitsterPhase { Place, Challenge, Reveal, Finished }

/// <summary>
/// The music game Hitster (the Original rules), two to eight players. Everyone starts with one song on their timeline (oldest to the left) and three tokens.
/// Each turn a song is played without its year; the player on turn puts it where it belongs on their own timeline. The others may pay a token to
/// challenge by choosing another place, then the year is shown. If the placement was right the player keeps the song; if not, the first challenger
/// (in turn order) who was right takes it, and if nobody was it is dropped. Tokens also buy a new song (skip, 1 token) on your turn, and three tokens buy
/// a song that goes straight onto your timeline in the right place. Naming artist and title gives a token. The first to have ten songs on their timeline wins.
/// The whole game is plain data, so it can be saved as JSON between moves.
/// </summary>
public sealed class HitsterGame
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 8;
    public const int CardsToWin = 10;
    public const int StartTokens = 3;
    public const int BuyCost = 3;

    // the state (public so that it can be saved as JSON)
    public List<Guid> Players { get; set; } = [];
    public List<List<HitsterCard>> Timelines { get; set; } = [];
    public List<int> Tokens { get; set; } = [];
    public List<HitsterCard> Deck { get; set; } = [];
    public HitsterCard? Current { get; set; }
    public int Turn { get; set; }
    public HitsterPhase Phase { get; set; }
    public int? PlacedSlot { get; set; }
    public bool BonusEarned { get; set; }
    public List<HitsterChallenge> Challenges { get; set; } = [];
    public List<int> Passed { get; set; } = [];
    /// <summary>The seat whose phone plays the music.</summary>
    public int DjSeat { get; set; }
    public HitsterResult? Last { get; set; }
    public int? WinnerSeat { get; set; }
    public int Turns { get; set; }

    [JsonIgnore] public int Count => Players.Count;
    public int SeatOf(Guid user) => Players.IndexOf(user);

    public static HitsterGame Start(IReadOnlyList<Guid> players, IReadOnlyList<HitsterCard> songs, int dj, Random random)
    {
        if (players.Count is < MinPlayers or > MaxPlayers || players.Distinct().Count() != players.Count) throw new DomainException($"Hitster spelas av {MinPlayers} till {MaxPlayers} olika spelare.");
        if (songs.Count < players.Count * (CardsToWin - 1) + 5) throw new DomainException("Det finns för få låtar för så många spelare.");
        var game = new HitsterGame
        {
            Players = [.. players], Tokens = [.. players.Select(_ => StartTokens)], Timelines = [.. players.Select(_ => new List<HitsterCard>())],
            Deck = [.. songs.OrderBy(_ => random.Next())], Turn = random.Next(players.Count), DjSeat = Math.Clamp(dj, 0, players.Count - 1),
        };
        foreach (var line in game.Timelines) line.Add(game.Pop());
        game.Draw();
        return game;
    }

    private HitsterCard Pop()
    {
        var card = Deck[^1];
        Deck.RemoveAt(Deck.Count - 1);
        return card;
    }

    /// <summary>Takes the next song to play. When the deck is empty the game ends and whoever has most songs wins.</summary>
    private void Draw()
    {
        if (Deck.Count == 0) { FinishByCount(); return; }
        Current = Pop();
        Phase = HitsterPhase.Place;
        PlacedSlot = null;
        BonusEarned = false;
        Challenges = [];
        Passed = [];
        Turns++;
    }

    private void FinishByCount()
    {
        var most = Timelines.Max(t => t.Count);
        WinnerSeat = Enumerable.Range(0, Count).First(s => Timelines[s].Count == most);
        Phase = HitsterPhase.Finished;
    }

    /// <summary>Whether a song from this year fits at the given place on a timeline (the same year may stand on either side).</summary>
    public static bool Fits(IReadOnlyList<HitsterCard> timeline, int slot, int year) =>
        slot >= 0 && slot <= timeline.Count && (slot == 0 || timeline[slot - 1].Year <= year) && (slot == timeline.Count || year <= timeline[slot].Year);

    private static void InsertInOrder(List<HitsterCard> timeline, HitsterCard card)
    {
        var at = timeline.FindIndex(c => c.Year > card.Year);
        timeline.Insert(at < 0 ? timeline.Count : at, card);
    }

    private void RequirePhase(HitsterPhase phase)
    {
        if (Phase != phase) throw new DomainException(Phase == HitsterPhase.Finished ? "Spelet är slut." : "Det går inte just nu.");
    }

    private void RequireTurn(int seat)
    {
        if (seat != Turn) throw new DomainException("Det är inte din tur.");
    }

    // ---- On your turn ----

    /// <summary>Pays a token to throw the song away and get another one.</summary>
    public void Skip(int seat)
    {
        RequirePhase(HitsterPhase.Place); RequireTurn(seat);
        if (Tokens[seat] < 1) throw new DomainException("Du har ingen marker.");
        Tokens[seat]--;
        Draw();
    }

    /// <summary>Pays three tokens for a song that goes onto your timeline in the right place.</summary>
    public void Buy(int seat)
    {
        RequirePhase(HitsterPhase.Place); RequireTurn(seat);
        if (Tokens[seat] < BuyCost) throw new DomainException($"Det kostar {BuyCost} marker.");
        if (Deck.Count == 0) throw new DomainException("Det finns inga låtar kvar.");
        Tokens[seat] -= BuyCost;
        InsertInOrder(Timelines[seat], Pop());
        if (Timelines[seat].Count >= CardsToWin) { WinnerSeat = seat; Phase = HitsterPhase.Finished; }
    }

    /// <summary>Puts the song at a place on your timeline (0 is before the first song). <paramref name="bonus"/> gives a token (artist and title were named).</summary>
    public void Place(int seat, int slot, bool bonus)
    {
        RequirePhase(HitsterPhase.Place); RequireTurn(seat);
        if (slot < 0 || slot > Timelines[seat].Count) throw new DomainException("Där finns ingen plats.");
        PlacedSlot = slot;
        BonusEarned = bonus;
        if (bonus) Tokens[seat]++;
        Phase = HitsterPhase.Challenge;
        Challenges = [];
        Passed = [];
        TryResolve();
    }

    // ---- When somebody else has placed it ----

    public bool CanChallenge(int seat) => Phase == HitsterPhase.Challenge && seat != Turn && Tokens[seat] >= 1 && !Decided(seat);

    public bool Decided(int seat) => Passed.Contains(seat) || Challenges.Any(c => c.Seat == seat);

    /// <summary>Pays a token to say that the song belongs at another place on the timeline of the player whose turn it is.</summary>
    public void Challenge(int seat, int slot)
    {
        RequirePhase(HitsterPhase.Challenge);
        if (seat == Turn) throw new DomainException("Du kan inte utmana dig själv.");
        if (Decided(seat)) throw new DomainException("Du har redan svarat.");
        if (Tokens[seat] < 1) throw new DomainException("Du har ingen marker.");
        if (slot < 0 || slot > Timelines[Turn].Count) throw new DomainException("Där finns ingen plats.");
        if (slot == PlacedSlot) throw new DomainException("Så har redan spelaren placerat den.");
        if (Challenges.Any(c => c.Slot == slot)) throw new DomainException("Någon har redan valt den platsen.");
        Tokens[seat]--;
        Challenges.Add(new HitsterChallenge { Seat = seat, Slot = slot });
        TryResolve();
    }

    public void Pass(int seat)
    {
        RequirePhase(HitsterPhase.Challenge);
        if (seat == Turn) throw new DomainException("Det är du som har placerat.");
        if (!Decided(seat)) Passed.Add(seat);
        TryResolve();
    }

    /// <summary>The player on turn or the DJ does not want to wait any longer: whoever has not answered passes.</summary>
    public void CloseChallenges(int seat)
    {
        RequirePhase(HitsterPhase.Challenge);
        if (seat != Turn && seat != DjSeat) throw new DomainException("Bara spelaren på tur eller den som spelar musiken kan avgöra.");
        Resolve();
    }

    private void TryResolve()
    {
        if (Phase == HitsterPhase.Challenge && Enumerable.Range(0, Count).All(s => s == Turn || Tokens[s] < 1 || Decided(s))) Resolve();
    }

    private void Resolve()
    {
        var card = Current!;
        var line = Timelines[Turn];
        var slot = PlacedSlot!.Value;
        var activeCorrect = Fits(line, slot, card.Year);
        int? winner = null;
        if (activeCorrect) winner = Turn;
        else
        {
            // the challengers in turn order, starting with the one after the player on turn
            for (var step = 1; step < Count && winner is null; step++)
            {
                var seat = (Turn + step) % Count;
                if (Challenges.FirstOrDefault(c => c.Seat == seat) is { } c && Fits(line, c.Slot, card.Year)) winner = seat;
            }
        }
        if (winner is { } w) InsertInOrder(Timelines[w], card);

        Last = new HitsterResult { Card = card, ActiveSeat = Turn, PlacedSlot = slot, ActiveCorrect = activeCorrect, WinnerSeat = winner, BonusToken = BonusEarned, Challenges = [.. Challenges] };
        if (winner is { } ws && Timelines[ws].Count >= CardsToWin) { WinnerSeat = ws; Phase = HitsterPhase.Finished; }
        else Phase = HitsterPhase.Reveal;
    }

    /// <summary>On to the next player's turn, once the year has been shown. Doing it twice does nothing.</summary>
    public void Next()
    {
        if (Phase != HitsterPhase.Reveal) return;
        Turn = (Turn + 1) % Count;
        Draw();
    }

    /// <summary>The seat that plays the music from now on.</summary>
    public void SetDj(int seat)
    {
        if (seat < 0 || seat >= Count) throw new DomainException("Du är inte med i spelet.");
        DjSeat = seat;
    }
}

/// <summary>Is a typed artist or title close enough to the real one? Forgiving about case, accents, punctuation, "the" and what stands in brackets.</summary>
public static class HitsterGuess
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var t = System.Text.RegularExpressions.Regex.Replace(text, @"\(.*?\)|\[.*?\]", " ");
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\b(feat|ft)\b\.?.*$", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var chars = t.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray();
        var words = new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 1 && words[0] == "the") words.RemoveAt(0);
        return string.Join(' ', words);
    }

    public static bool Matches(string? guess, string actual)
    {
        var g = Normalize(guess);
        var a = Normalize(actual);
        if (g.Length < 2 || a.Length == 0) return false;
        if (g == a) return true;
        // one inside the other as whole words, and the shorter must be most of the longer ("love" is not "Love Story")
        var shorter = Math.Min(g.Length, a.Length);
        var longer = Math.Max(g.Length, a.Length);
        return g.Length >= 3 && shorter * 10 >= longer * 6 && (($" {a} ").Contains($" {g} ") || ($" {g} ").Contains($" {a} "));
    }
}
