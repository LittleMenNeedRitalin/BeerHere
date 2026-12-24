using System.Text.Json.Serialization;
using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Cards;

public enum Suit { Clubs, Diamonds, Hearts, Spades }

/// <summary>A playing card. The rank is 2 to 14, where 14 is the ace. Cards are written as a suit letter and a rank: "S2", "HA", "D10", "CK".</summary>
public readonly record struct Card(Suit Suit, int Rank)
{
    private const string SuitLetters = "CDHS";
    private const string Faces = "JQKA";

    public override string ToString() => SuitLetters[(int)Suit] + (Rank <= 10 ? Rank.ToString() : Faces[Rank - 11].ToString());

    public static Card Parse(string code)
    {
        var suit = string.IsNullOrEmpty(code) ? -1 : SuitLetters.IndexOf(code[0]);
        if (suit < 0 || code.Length < 2) throw new DomainException("Ogiltigt kort.");
        var rankText = code[1..];
        var face = rankText.Length == 1 ? Faces.IndexOf(rankText[0]) : -1;
        var rank = face >= 0 ? 11 + face : int.TryParse(rankText, out var n) && n is >= 2 and <= 10 ? n : 0;
        if (rank == 0) throw new DomainException("Ogiltigt kort.");
        return new Card((Suit)suit, rank);
    }

    public static IEnumerable<Card> Deck() => Enum.GetValues<Suit>().SelectMany(s => Enumerable.Range(2, 13).Select(r => new Card(s, r)));
}

public enum PokerRank { HighCard, Pair, TwoPair, ThreeOfAKind, Straight, Flush, FullHouse, FourOfAKind, StraightFlush, RoyalFlush }

/// <summary>What a hand of five cards is worth in Chicago: pair 1, two pairs 2, three of a kind 3, straight 4, flush 5, full house 6, four of a kind 8, straight flush 10, royal flush 52.</summary>
public static class PokerHand
{
    public static PokerRank Rank(IReadOnlyList<Card> hand)
    {
        if (hand.Count != 5) throw new DomainException("En hand har fem kort.");
        var ranks = hand.Select(c => c.Rank).OrderBy(r => r).ToList();
        var flush = hand.All(c => c.Suit == hand[0].Suit);
        var straight = ranks.Zip(ranks.Skip(1), (a, b) => b - a).All(d => d == 1) || ranks.SequenceEqual([2, 3, 4, 5, 14]);   // the ace can also be low
        var groups = ranks.GroupBy(r => r).Select(g => g.Count()).OrderByDescending(c => c).ToList();

        if (flush && straight) return ranks.SequenceEqual([10, 11, 12, 13, 14]) ? PokerRank.RoyalFlush : PokerRank.StraightFlush;
        if (groups[0] == 4) return PokerRank.FourOfAKind;
        if (groups[0] == 3 && groups[1] == 2) return PokerRank.FullHouse;
        if (flush) return PokerRank.Flush;
        if (straight) return PokerRank.Straight;
        if (groups[0] == 3) return PokerRank.ThreeOfAKind;
        if (groups[0] == 2 && groups[1] == 2) return PokerRank.TwoPair;
        return groups[0] == 2 ? PokerRank.Pair : PokerRank.HighCard;
    }

    public static int Points(PokerRank rank) => rank switch
    {
        PokerRank.Pair => 1, PokerRank.TwoPair => 2, PokerRank.ThreeOfAKind => 3, PokerRank.Straight => 4, PokerRank.Flush => 5,
        PokerRank.FullHouse => 6, PokerRank.FourOfAKind => 8, PokerRank.StraightFlush => 10, PokerRank.RoyalFlush => 52, _ => 0,
    };

    public static string Name(PokerRank rank) => rank switch
    {
        PokerRank.Pair => "par", PokerRank.TwoPair => "två par", PokerRank.ThreeOfAKind => "triss", PokerRank.Straight => "stege", PokerRank.Flush => "färg",
        PokerRank.FullHouse => "kåk", PokerRank.FourOfAKind => "fyrtal", PokerRank.StraightFlush => "stegfärg", PokerRank.RoyalFlush => "royal stegfärg", _ => "ingenting",
    };
}

public enum ChicagoPhase { Exchange, Announce, Play, RoundOver, Finished }

/// <summary>
/// The card game Chicago, for two to five players, to 52 points. Each round: five cards each, three exchanges (each time everyone swaps any of their cards for new
/// ones; when the deck runs out the cards that were swapped away are shuffled and used again), then everyone may announce "Chicago" (a promise to take all five tricks), then five tricks are played (follow the suit if you can, the highest card of
/// the suit led wins, there is no trump). Poker hands score for everyone, the last trick gives 5 points (10 if it is won with the spade 2), and a Chicago
/// gives 15 points if it holds and takes 15 off if it does not. A royal flush is worth 52 and so wins the game. The first to 52 wins.
/// The whole game is plain data, so it can be saved as JSON between moves.
/// </summary>
public sealed class ChicagoGame
{
    public const int Target = 52;
    public const int MinPlayers = 2;
    public const int MaxPlayers = 5;
    public const int ChicagoPoints = 15;

    /// <summary>From this many points a player may no longer swap cards ("köpstopp"): they play the five they were dealt.</summary>
    public const int BuyStopAt = 46;

    /// <summary>A player needs at least this many points to say "Chicago".</summary>
    public const int ChicagoMinScore = 15;

    public bool IsBuyStop(int seat) => Scores[seat] >= BuyStopAt;
    public bool MayAnnounceChicago(int seat) => Scores[seat] >= ChicagoMinScore;

    /// <summary>How many times everyone may swap cards before the tricks.</summary>
    public const int Exchanges = 3;

    // the state (public so that it can be saved as JSON)
    public List<Guid> Players { get; set; } = [];
    public List<int> Scores { get; set; } = [];
    public int Dealer { get; set; }
    public int Round { get; set; }
    public ChicagoPhase Phase { get; set; }
    public List<List<string>> Hands { get; set; } = [];
    public List<string> Deck { get; set; } = [];
    public List<bool> Exchanged { get; set; } = [];          // who has swapped in the exchange that is going on
    public int ExchangeNo { get; set; } = 1;                  // which exchange that is, from 1 to Exchanges
    public List<string> Discards { get; set; } = [];          // cards swapped away, used again if the deck runs out
    public List<int> Announced { get; set; } = [];          // -1 not decided, 0 no, 1 Chicago
    public List<List<string>> Kept { get; set; } = [];       // the hands after the exchange, which the poker points are counted on
    public List<string?> OpenCards { get; set; } = [];       // a player who swapped just one card shows the new one to everybody
    public bool PokerScored { get; set; }                     // the poker points of this round have been given (after the last exchange)
    public int Leader { get; set; }
    public int Turn { get; set; }
    public int TrickNo { get; set; }
    public List<string?> Trick { get; set; } = [];           // what each seat has played to the trick now
    public List<int> TricksWon { get; set; } = [];
    public string? LastTrick { get; set; }                    // the winner and the cards of the trick that was just taken, for showing
    public List<string> RoundLog { get; set; } = [];          // what the round gave, line by line
    public int? WinnerSeat { get; set; }

    [JsonIgnore] public int Count => Players.Count;

    public static ChicagoGame Start(IReadOnlyList<Guid> players, Random random)
    {
        if (players.Count is < MinPlayers or > MaxPlayers || players.Distinct().Count() != players.Count) throw new DomainException($"Chicago spelas av {MinPlayers} till {MaxPlayers} olika spelare.");
        var game = new ChicagoGame { Players = [.. players], Scores = [.. players.Select(_ => 0)], Dealer = random.Next(players.Count), Round = 0 };
        game.Deal(random);
        return game;
    }

    public int SeatOf(Guid user) => Players.IndexOf(user);

    private void Deal(Random random)
    {
        Round++;
        Deck = [.. Card.Deck().OrderBy(_ => random.Next()).Select(c => c.ToString())];
        Hands = [.. Players.Select(_ => new List<string>())];
        for (var i = 0; i < 5; i++) foreach (var hand in Hands) { hand.Add(Deck[^1]); Deck.RemoveAt(Deck.Count - 1); }
        Exchanged = [.. Players.Select(_ => false)];
        ExchangeNo = 1;
        Discards = [];
        Announced = [.. Players.Select(_ => -1)];
        Kept = [];
        OpenCards = [.. Players.Select(_ => (string?)null)];
        PokerScored = false;
        TricksWon = [.. Players.Select(_ => 0)];
        Trick = [.. Players.Select(_ => (string?)null)];
        LastTrick = null;
        RoundLog = [];
        TrickNo = 0;
        Phase = ChicagoPhase.Exchange;
        Advance();
    }

    /// <summary>
    /// A player swaps some of their cards (none is also fine) for new ones from the deck. In each exchange everyone does this once, in any order; when all
    /// have, the next exchange begins, and after the last one it is time to announce.
    /// </summary>
    public void Exchange(int seat, IReadOnlyCollection<string> discards, Random? random = null)
    {
        if (Phase != ChicagoPhase.Exchange) throw new DomainException("Det är inte dags att byta kort.");
        if (Exchanged[seat]) throw new DomainException("Du har redan bytt den här gången.");
        var hand = Hands[seat];
        var drop = discards.Distinct().ToList();
        if (drop.Count != discards.Count || drop.Any(c => !hand.Contains(c))) throw new DomainException("Du kan bara byta kort som du har.");
        if (drop.Count > 0 && IsBuyStop(seat)) throw new DomainException($"Köpstopp: från {BuyStopAt} poäng får man inte byta kort.");

        // the new cards come first, so that nobody gets back what they swap away this time
        var drawn = new List<string>();
        while (drawn.Count < drop.Count)
        {
            if (Deck.Count == 0)
            {
                if (Discards.Count == 0) throw new DomainException("Det finns inte så många kort kvar i leken.");
                Deck = [.. Discards.OrderBy(_ => (random ?? Random.Shared).Next())];
                Discards = [];
            }
            drawn.Add(Deck[^1]);
            Deck.RemoveAt(Deck.Count - 1);
        }
        foreach (var c in drop) { hand.Remove(c); Discards.Add(c); }
        hand.AddRange(drawn);
        while (OpenCards.Count < Count) OpenCards.Add(null);
        OpenCards[seat] = drop.Count == 1 ? drawn[0] : null;   // keeping four and swapping one: the new card is turned face up

        Exchanged[seat] = true;
        Advance();
    }

    /// <summary>Moves on when everybody has swapped: to the next exchange, or to announcing. Players on köpstopp keep their cards without being asked.</summary>
    private void Advance()
    {
        while (Phase == ChicagoPhase.Exchange)
        {
            for (var s = 0; s < Count; s++) if (IsBuyStop(s)) Exchanged[s] = true;
            if (!Exchanged.All(x => x)) return;
            if (ExchangeNo < Exchanges) { ExchangeNo++; Exchanged = [.. Players.Select(_ => false)]; }
            else { Phase = ChicagoPhase.Announce; ScorePokerHands(); }
        }
    }

    /// <summary>
    /// The poker points are given when the last exchange is done, and only for the best hand at the table: with a full house and a three of a kind, only the
    /// full house scores. Hands that are equally good (the same kind of hand) all score.
    /// </summary>
    private void ScorePokerHands()
    {
        if (PokerScored) return;
        PokerScored = true;
        if (Kept.Count != Count) Kept = [.. Hands.Select(h => new List<string>(h))];
        var ranks = Kept.Select(h => PokerHand.Rank([.. h.Select(Card.Parse)])).ToList();
        var best = ranks.Max();
        var points = PokerHand.Points(best);
        if (points <= 0) return;
        for (var s = 0; s < Count; s++)
        {
            if (ranks[s] != best) continue;
            Scores[s] += points;
            RoundLog.Add($"#{s}|{points}|{PokerHand.Name(best)}");
        }
    }

    /// <summary>Says "Chicago" (a promise to take all five tricks) or not. When everyone has said, the tricks begin.</summary>
    public void Announce(int seat, bool chicago)
    {
        if (Phase != ChicagoPhase.Announce) throw new DomainException("Det är inte dags att säga Chicago.");
        if (Announced[seat] != -1) throw new DomainException("Du har redan bestämt dig.");
        if (chicago && !MayAnnounceChicago(seat)) throw new DomainException($"Du måste ha minst {ChicagoMinScore} poäng för att kunna säga Chicago.");
        Announced[seat] = chicago ? 1 : 0;
        if (Announced.Any(a => a == -1)) return;

        OpenCards = [.. Players.Select(_ => (string?)null)];
        // Whoever said Chicago leads the first trick (the first of them from the dealer's left if several did); otherwise the player after the dealer.
        var first = Enumerable.Range(1, Count).Select(o => (Dealer + o) % Count).ToList();
        Leader = Turn = first.FirstOrDefault(x => Announced[x] == 1, first[0]);
        TrickNo = 1;
        Phase = ChicagoPhase.Play;
    }

    /// <summary>The cards the player may play now: the suit that was led if they have it, otherwise anything.</summary>
    public IReadOnlyList<string> LegalCards(int seat)
    {
        if (Phase != ChicagoPhase.Play || seat != Turn) return [];
        var hand = Hands[seat];
        if (Led is not { } suit) return hand;
        var same = hand.Where(c => Card.Parse(c).Suit == suit).ToList();
        return same.Count > 0 ? same : hand;
    }

    /// <summary>The suit that was led to this trick, once the leader has played.</summary>
    private Suit? Led => Trick[Leader] is { } led ? Card.Parse(led).Suit : null;

    public void Play(int seat, string code)
    {
        if (Phase != ChicagoPhase.Play) throw new DomainException("Det är inte dags att spela kort.");
        if (seat != Turn) throw new DomainException("Det är inte din tur.");
        if (!LegalCards(seat).Contains(code)) throw new DomainException(Hands[seat].Contains(code) ? "Du måste följa färg." : "Du har inte det kortet.");

        Hands[seat].Remove(code);
        Trick[seat] = code;
        var next = Enumerable.Range(1, Count).Select(o => (Leader + o) % Count).FirstOrDefault(s => Trick[s] is null, -1);
        if (Trick.All(c => c is not null) || next < 0) { FinishTrick(); return; }
        Turn = next;
    }

    private void FinishTrick()
    {
        var suit = Card.Parse(Trick[Leader]!).Suit;
        var winner = Enumerable.Range(0, Count).Where(s => Card.Parse(Trick[s]!).Suit == suit).MaxBy(s => Card.Parse(Trick[s]!).Rank);
        var winningCard = Card.Parse(Trick[winner]!);
        TricksWon[winner]++;
        LastTrick = winner + ":" + string.Join(",", Enumerable.Range(0, Count).Select(s => Trick[s]));

        if (TrickNo < 5)
        {
            Leader = Turn = winner;
            Trick = [.. Players.Select(_ => (string?)null)];
            TrickNo++;
            return;
        }
        EndRound(winner, winningCard);
    }

    private void EndRound(int lastWinner, Card lastCard)
    {
        string Who(int s) => "#" + s;
        if (!PokerScored && Kept.Count == Count) ScorePokerHands();   // a game that was saved before the points were given early
        var last = lastCard is { Suit: Suit.Spades, Rank: 2 } ? 10 : 5;
        Scores[lastWinner] += last;
        RoundLog.Add($"{Who(lastWinner)}|{last}|sista sticket");
        for (var s = 0; s < Count; s++)
        {
            if (Announced[s] != 1) continue;
            var held = TricksWon[s] == 5;
            Scores[s] += held ? ChicagoPoints : -ChicagoPoints;
            RoundLog.Add($"{Who(s)}|{(held ? ChicagoPoints : -ChicagoPoints)}|Chicago");
        }

        var top = Scores.Max();
        if (top >= Target && Scores.Count(x => x == top) == 1)
        {
            WinnerSeat = Scores.IndexOf(top);
            Phase = ChicagoPhase.Finished;
            return;
        }
        Phase = ChicagoPhase.RoundOver;   // nobody has won yet, or the leaders are level: another round is played
    }

    /// <summary>Starts the next round (the dealer moves one seat on).</summary>
    public void NextRound(Random random)
    {
        if (Phase != ChicagoPhase.RoundOver) throw new DomainException("Rundan är inte slut än.");
        Dealer = (Dealer + 1) % Count;
        Deal(random);
    }
}
