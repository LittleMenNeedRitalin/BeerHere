using BeerHere.Domain.SharedKernel;

namespace BeerHere.Domain.Trivia;

public enum TriviaPhase { Roll, Move, Question, FinalPick, Finished }

/// <summary>What happened at the last answer, so everyone at the table can see it.</summary>
public sealed class TriviaLast
{
    public int Seat { get; set; }
    public int Category { get; set; }
    public string Question { get; set; } = "";
    public string Chosen { get; set; } = "";
    public string Right { get; set; } = "";
    public bool WasRight { get; set; }
    public bool GotWedge { get; set; }
    public bool Final { get; set; }
}

/// <summary>
/// A trivia game for two to six: a ring of 42 squares in six colours. You roll, choose which way to go, and answer a question of the colour you land on.
/// A right answer lets you roll again, and on a wedge square it earns that colour's wedge. A wrong answer passes the dice on.
/// With all six wedges you go to the middle, where the player after you picks the colour of one last question. Answer it right and you win.
/// Kept as JSON on the table and changed one move at a time. All chance comes from the <see cref="Random"/> the caller gives.
/// </summary>
public sealed class TriviaGame
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 6;
    public const int Squares = 42;
    public const int Categories = 6;
    public const int AllWedges = (1 << Categories) - 1;

    public List<Guid> Players { get; set; } = [];
    public List<int> Positions { get; set; } = [];
    public List<int> Wedges { get; set; } = [];
    public int Turn { get; set; }
    public TriviaPhase Phase { get; set; }
    public int Dice { get; set; }

    /// <summary>The question being asked: category, text and the four answers in the order they are shown.</summary>
    public int Category { get; set; }
    public string QuestionText { get; set; } = "";
    public List<string> Options { get; set; } = [];
    public int CorrectIndex { get; set; }
    public bool Final { get; set; }

    /// <summary>Questions already asked, as "category:index", so a question does not come back before the others are used up.</summary>
    public List<string> Asked { get; set; } = [];

    /// <summary>Questions these players have had in earlier games together. They are only asked again when nothing else is left in the category.</summary>
    public List<string> Seen { get; set; } = [];

    /// <summary>The questions from the last few games these players had together. When a category has nothing unseen left, these are still kept out for as long as anything else can be asked.</summary>
    public List<string> Recent { get; set; } = [];
    public TriviaLast? Last { get; set; }
    public int? WinnerSeat { get; set; }
    public int Moves { get; set; }

    /// <summary>The latest events as "seat|text", so the page can tell what has happened.</summary>
    public List<string> Log { get; set; } = [];
    private const int LogLength = 12;

    private void Note(int seat, string text)
    {
        Log.Add($"{seat}|{text}");
        if (Log.Count > LogLength) Log.RemoveAt(0);
    }

    private static string Name(int category) => TriviaBank.Name((TriviaCategory)category);

    public int Count => Players.Count;

    // ----- the board -----

    public static TriviaCategory CategoryOf(int square) => (TriviaCategory)(square % Categories);
    /// <summary>Every seventh square holds a wedge, and there is one for each colour.</summary>
    public static bool IsWedgeSquare(int square) => square % 7 == 0;
    /// <summary>A square that gives another roll without a question.</summary>
    public static bool IsRollAgain(int square) => square % 7 == 3;

    /// <summary>The difficulty of the questions: 0 easy, 1 medium, 2 hard, or -1 for all mixed.</summary>
    public int Level { get; set; } = -1;

    /// <param name="level">0 easy, 1 medium, 2 hard, -1 mixed.</param>
    /// <param name="seen">Questions the players have had in earlier games ("category:index"), so a rematch does not repeat them.</param>
    public static TriviaGame Start(IReadOnlyList<Guid> players, Random random, int level = -1, IEnumerable<string>? seen = null, IEnumerable<string>? recent = null)
    {
        if (players.Count is < MinPlayers or > MaxPlayers) throw new DomainException($"Det ska vara mellan {MinPlayers} och {MaxPlayers} spelare.");
        var order = players.OrderBy(_ => random.Next()).ToList();
        return new TriviaGame
        {
            Players = order,
            Positions = order.Select(_ => 0).ToList(),
            Wedges = order.Select(_ => 0).ToList(),
            Phase = TriviaPhase.Roll,
            Level = level is >= 0 and <= 2 ? level : -1,
            Seen = seen?.Distinct().ToList() ?? [],
            Recent = recent?.Distinct().ToList() ?? [],
        };
    }

    public int SeatOf(Guid user) => Players.IndexOf(user);
    public bool HasAllWedges(int seat) => Wedges[seat] == AllWedges;
    public int WedgeCount(int seat) => System.Numerics.BitOperations.PopCount((uint)Wedges[seat]);

    /// <summary>The player who chooses the colour of the last question.</summary>
    public int Chooser => (Turn + 1) % Count;

    /// <summary>The two squares the dice allows: forwards and backwards.</summary>
    public (int Forward, int Back) Targets(int seat) =>
        ((Positions[seat] + Dice) % Squares, ((Positions[seat] - Dice) % Squares + Squares) % Squares);

    // ----- the moves -----

    public void Roll(int seat, Random random)
    {
        Expect(TriviaPhase.Roll, seat, Turn);
        if (HasAllWedges(seat)) { Phase = TriviaPhase.FinalPick; Note(seat, "har alla sex bitar och går till mitten"); return; }
        Dice = random.Next(1, 7);
        Phase = TriviaPhase.Move;
        Note(seat, $"slog {Dice}");
    }

    public void Move(int seat, bool forward, Random random)
    {
        Expect(TriviaPhase.Move, seat, Turn);
        var (f, b) = Targets(seat);
        Positions[seat] = forward ? f : b;
        Moves++;
        var square = Positions[seat];
        Note(seat, $"gick {(forward ? "medurs" : "moturs")} till {Name((int)CategoryOf(square))}{(IsWedgeSquare(square) ? " (bitruta)" : "")}");
        if (IsRollAgain(square)) { Phase = TriviaPhase.Roll; Last = null; Note(seat, "kom till en slå-igen-ruta och kastar igen"); return; }
        Ask(CategoryOf(Positions[seat]), random);
    }

    /// <summary>The player after the one who goes to the middle picks the category of the last question.</summary>
    public void PickCategory(int seat, TriviaCategory category, Random random)
    {
        Expect(TriviaPhase.FinalPick, seat, Chooser);
        Final = true;
        Note(seat, $"valde {TriviaBank.Name(category)} som sista fråga");
        Ask(category, random);
    }

    public void Answer(int seat, int choice)
    {
        Expect(TriviaPhase.Question, seat, Turn);
        if (choice < 0 || choice >= Options.Count) throw new DomainException("Det svaret finns inte.");
        var right = choice == CorrectIndex;
        var last = new TriviaLast
        {
            Seat = seat, Category = Category, Question = QuestionText, Chosen = Options[choice], Right = Options[CorrectIndex], WasRight = right, Final = Final,
        };

        if (right)
        {
            if (Final) { WinnerSeat = seat; Phase = TriviaPhase.Finished; Note(seat, "svarade rätt på sista frågan och vann!"); }
            else
            {
                var bit = 1 << Category;
                if (IsWedgeSquare(Positions[seat]) && (Wedges[seat] & bit) == 0) { Wedges[seat] |= bit; last.GotWedge = true; }
                Phase = TriviaPhase.Roll;
                Note(seat, last.GotWedge ? $"svarade rätt och fick biten {Name(Category)}" : $"svarade rätt på {Name(Category)} och kastar igen");
            }
        }
        else
        {
            Note(seat, Final ? "svarade fel på sista frågan" : $"svarade fel på {Name(Category)}");
            Turn = (Turn + 1) % Count;
            Phase = TriviaPhase.Roll;
        }
        Final = false;
        Last = last;
        QuestionText = "";
        Options = [];
    }

    private void Ask(TriviaCategory category, Random random)
    {
        var all = TriviaBank.Of(category);
        var key = (int)category + ":";
        var pool = Enumerable.Range(0, all.Count).Where(i => Level < 0 || (int)all[i].Level == Level).ToList();
        if (pool.Count == 0) pool = Enumerable.Range(0, all.Count).ToList();
        // first what nobody here has had, then what was not in the last games, then anything not asked in this game
        var free = pool.Where(i => !Asked.Contains(key + i) && !Seen.Contains(key + i)).ToList();
        if (free.Count == 0) free = pool.Where(i => !Asked.Contains(key + i) && !Recent.Contains(key + i)).ToList();
        if (free.Count == 0) free = pool.Where(i => !Asked.Contains(key + i)).ToList();
        if (free.Count == 0) { Asked.RemoveAll(a => a.StartsWith(key, StringComparison.Ordinal)); free = pool; }
        var index = free[random.Next(free.Count)];
        Asked.Add(key + index);

        var q = all[index];
        var options = q.Options.OrderBy(_ => random.Next()).ToList();
        Category = (int)category;
        QuestionText = q.Text;
        Options = options;
        CorrectIndex = options.IndexOf(q.Right);
        Phase = TriviaPhase.Question;
    }

    private void Expect(TriviaPhase phase, int seat, int who)
    {
        if (Phase == TriviaPhase.Finished) throw new DomainException("Spelet är slut.");
        if (Phase != phase) throw new DomainException("Det går inte just nu.");
        if (seat != who) throw new DomainException("Det är inte din tur.");
    }
}
