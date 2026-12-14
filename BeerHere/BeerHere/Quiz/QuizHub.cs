using System.Collections.Concurrent;
using System.Text.Json;

namespace BeerHere.Quiz;

/// <summary>
/// The live quiz night. One game at a time (the app runs as a single instance): the host moves between questions and plays the music, the teams type
/// their answers on their phones. The state is kept in memory and also saved to a file after every change, so that a restart or a new version in the middle
/// of the evening does not lose the teams, the answers, the points or the hosts.
/// </summary>
public sealed class QuizHub
{
    public enum Phase { Lobby, Question, Locked, Finished }

    public sealed class Team(string name)
    {
        public string Name { get; } = name;
        // concurrent, since the pages read them while the teams are typing
        public ConcurrentDictionary<int, string> Answers { get; } = [];
        /// <summary>Host decisions that override the automatic marking.</summary>
        public ConcurrentDictionary<int, int> Overrides { get; } = [];
        public ConcurrentDictionary<int, bool> Bonus { get; } = [];
        /// <summary>Dyslexia mode for this team: misspellings are forgiven more.</summary>
        public volatile bool Lenient;
        /// <summary>When the current text of each answer was sent (ticks, UTC): the fastest correct teams get a speed bonus.</summary>
        public ConcurrentDictionary<int, long> AnswerAt { get; } = [];
    }

    private readonly Lock gate = new();
    private readonly Dictionary<string, Team> teams = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, string> members = [];
    private readonly HashSet<Guid> hosts = [];
    private readonly string? file;

    public QuizHub(Microsoft.Extensions.Configuration.IConfiguration? configuration = null, Microsoft.Extensions.Logging.ILogger<QuizHub>? logger = null, QuizLibrary? library = null, VenueLibrary? venues = null, QuizHistory? history = null, TimeProvider? time = null)
    {
        this.history = history ?? new QuizHistory();
        this.time = time ?? TimeProvider.System;
        this.venues = venues ?? new VenueLibrary();
        this.logger = logger;
        this.library = library ?? new QuizLibrary();
        file = configuration?["Quiz:StateFile"] is { Length: > 0 } path ? path : configuration is null ? null : Path.Combine(AppContext.BaseDirectory, "App_Data", "quiz-state.json");
        Load();
    }

    private readonly Microsoft.Extensions.Logging.ILogger<QuizHub>? logger;
    private readonly QuizLibrary library;
    private readonly VenueLibrary venues;
    private readonly QuizHistory history;
    private readonly TimeProvider time;
    private readonly HashSet<int> revealed = [];

    // ---- Saved between runs ----

    private sealed record SavedTeam(string Name, Dictionary<int, string> Answers, Dictionary<int, int> Overrides, List<int> Bonus, bool Lenient = false, Dictionary<int, long>? AnswerAt = null);
    private sealed record Saved(List<Guid> Hosts, List<SavedTeam> Teams, Dictionary<Guid, string> Members, Phase State, int Index, bool ShowAnswers, string? QuizId = null, bool Lenient = true, string? VenueId = null, List<int>? Revealed = null, Guid NightId = default, bool SpeedBonus = true);

    private void Save()
    {
        if (file is null) return;
        try
        {
            Saved saved;
            lock (gate)
                saved = new(hosts.ToList(), teams.Values.Select(t => new SavedTeam(t.Name, new(t.Answers), new(t.Overrides), t.Bonus.Keys.ToList(), t.Lenient, new(t.AnswerAt))).ToList(), new(members), State, Index, ShowAnswers, QuizData.Active.Id, Lenient, VenueId, revealed.ToList(), NightId, SpeedBonus);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(saved));
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not save the quiz state"); }
    }

    private void Load()
    {
        if (file is null || !File.Exists(file)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(file));
            if (saved is null) return;
            QuizData.Activate(library.Get(saved.QuizId) ?? QuizData.Builtin);
            lock (gate)
            {
                VenueId = saved.VenueId; NightId = saved.NightId; SpeedBonus = saved.SpeedBonus;
                foreach (var n in saved.Revealed ?? []) revealed.Add(n);
                foreach (var h in saved.Hosts) hosts.Add(h);
                foreach (var st in saved.Teams)
                {
                    var t = new Team(st.Name) { Lenient = st.Lenient };
                    foreach (var (k, v) in st.Answers) t.Answers[k] = v;
                    foreach (var (k, v) in st.Overrides) t.Overrides[k] = v;
                    foreach (var k in st.Bonus) t.Bonus[k] = true;
                    foreach (var (k, v) in st.AnswerAt ?? []) t.AnswerAt[k] = v;
                    teams[st.Name] = t;
                }
                foreach (var (user, team) in saved.Members) if (teams.ContainsKey(team)) members[user] = team;
                State = saved.State; Index = Math.Clamp(saved.Index, 0, QuizData.Questions.Length - 1); ShowAnswers = saved.ShowAnswers;
            }
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not read the saved quiz state; starting fresh"); }
    }

    public bool IsHost(Guid user) { lock (gate) return hosts.Contains(user); }
    public IReadOnlyList<Guid> Hosts() { lock (gate) return hosts.ToList(); }
    public void SetHost(Guid user, bool on) { lock (gate) { if (on) hosts.Add(user); else hosts.Remove(user); } Raise(); }

    public event Action? Changed;

    // ---- The music can play on the TV page instead of on the host's own device ----

    /// <summary>A command from the host to the player on the TV page: "load" (with a track), "toggle", "play", "pause", "restart", "skip" (to a second) or "stop".</summary>
    public sealed record PlayerCommand(string Kind, double Arg = 0, string? TrackId = null, bool Autoplay = false, int Start = 0);

    public event Action<PlayerCommand>? Command;

    /// <summary>True when the music is played by the TV page, which is the one that is connected to the speakers. The host then only steers it.</summary>
    public bool AudioOnTv { get; private set; }

    /// <summary>Which of the tracks of the question is loaded (a question can have three).</summary>
    public int Track { get; private set; }

    public void SetAudioOnTv(bool on) { AudioOnTv = on; Changed?.Invoke(); }

    public void Send(string kind, double arg = 0) => Command?.Invoke(new PlayerCommand(kind, arg));

    public void LoadTrack(int n, bool autoplay)
    {
        if (Current.Tracks.Length == 0) return;   // a question without music
        lock (gate) Track = Math.Clamp(n, 0, Current.Tracks.Length - 1);
        Command?.Invoke(new PlayerCommand("load", 0, Current.Tracks[Track], autoplay, Current.Start));
        Changed?.Invoke();
    }

    // ---- Which quiz, and dyslexia mode ----

    /// <summary>Dyslexia mode for everyone, on by default: it is enough that the answer sounds right and is understandable. The host can turn it off.</summary>
    public bool Lenient { get; private set; } = true;

    public void SetLenient(bool on) { Lenient = on; Raise(); }

    public void SetTeamLenient(string team, bool on)
    {
        lock (gate) { if (teams.TryGetValue(team, out var t)) t.Lenient = on; }
        Raise();
    }

    public bool IsLenient(string team) { lock (gate) return Lenient || (teams.TryGetValue(team, out var t) && t.Lenient); }

    /// <summary>Where the quiz is run: the look of the big screen and the phones.</summary>
    public string? VenueId { get; private set; }

    public Venue Venue => venues.Get(VenueId);

    public void SelectVenue(string id) { VenueId = venues.Get(id).Id; Raise(); }

    public bool InPlay => State is Phase.Question or Phase.Locked;

    /// <summary>Picks which quiz to run. The answers belong to the questions of one quiz, so they are cleared; the teams stay.</summary>
    public void SelectQuiz(string id)
    {
        var quiz = library.Get(id) ?? throw new ArgumentException("Quizet finns inte.");
        if (quiz.Questions.Length == 0) throw new InvalidOperationException("Quizet har inga frågor än.");
        lock (gate)
        {
            QuizData.Activate(quiz);
            foreach (var t in teams.Values) { t.Answers.Clear(); t.Overrides.Clear(); t.Bonus.Clear(); t.AnswerAt.Clear(); }
            revealed.Clear(); NightId = default;
            State = Phase.Lobby; Index = 0; ShowAnswers = false; Track = 0;
        }
        Raise();
    }

    /// <summary>Picks up an edit of the quiz that is being run (only while no question is open).</summary>
    public void ReloadActive()
    {
        var quiz = library.Get(QuizData.Active.Id);
        if (quiz is null) return;
        lock (gate)
        {
            QuizData.Activate(quiz);
            Index = Math.Clamp(Index, 0, quiz.Questions.Length - 1);
        }
        Raise();
    }

    public Phase State { get; private set; } = Phase.Lobby;
    public int Index { get; private set; }
    public bool ShowAnswers { get; private set; }
    public QuizQuestion Current => QuizData.Questions[Index];
    public QuizRound CurrentRound => QuizData.Rounds.FirstOrDefault(r => r.Number == Current.Round) ?? QuizData.Rounds[0];

    public string? TeamOf(Guid user) { lock (gate) return members.GetValueOrDefault(user); }

    public void Join(Guid user, string teamName)
    {
        var name = teamName.Trim();
        if (name.Length is < 1 or > 40) throw new ArgumentException("Lagnamnet ska vara 1–40 tecken.");
        lock (gate)
        {
            if (!teams.ContainsKey(name)) teams[name] = new Team(name);
            members[user] = teams[name].Name;
        }
        Raise();
    }

    public void Leave(Guid user) { lock (gate) members.Remove(user); Raise(); }

    public void Answer(Guid user, string text)
    {
        lock (gate)
        {
            if (State != Phase.Question) throw new InvalidOperationException("Frågan är stängd.");
            if (!members.TryGetValue(user, out var t)) throw new InvalidOperationException("Gå med i ett lag först.");
            var value = text.Trim();
            if (value.Length > 120) value = value[..120];
            var team = teams[t];
            if (!team.Answers.TryGetValue(Current.Number, out var before) || before != value)
            {
                team.Answers[Current.Number] = value;
                team.AnswerAt[Current.Number] = time.GetUtcNow().UtcTicks;
            }
        }
        Raise();
    }

    public string? AnswerOf(string team, int number)
    {
        lock (gate) return teams.TryGetValue(team, out var t) ? t.Answers.GetValueOrDefault(number) : null;
    }

    public int PointsFor(Team t, QuizQuestion q)
    {
        if (t.Overrides.TryGetValue(q.Number, out var p)) return p;
        return QuizData.IsCorrect(q, t.Answers.GetValueOrDefault(q.Number), Lenient || t.Lenient) ? q.Points : 0;
    }

    /// <summary>The fastest teams with a correct answer get extra points: 2 for the first, 1 for the second. Only counts when there is more than one team.</summary>
    public bool SpeedBonus { get; private set; } = true;

    public void SetSpeedBonus(bool on) { SpeedBonus = on; Raise(); }

    public const int FirstBonus = 2, SecondBonus = 1;

    public int SpeedBonusFor(Team t, QuizQuestion q)
    {
        if (!SpeedBonus || !t.AnswerAt.TryGetValue(q.Number, out var mine) || PointsFor(t, q) <= 0) return 0;
        lock (gate)
        {
            if (teams.Count < 2) return 0;
            var faster = teams.Values.Count(o => o != t && PointsFor(o, q) > 0 && o.AnswerAt.TryGetValue(q.Number, out var theirs)
                && (theirs < mine || (theirs == mine && string.CompareOrdinal(o.Name, t.Name) < 0)));
            return faster == 0 ? FirstBonus : faster == 1 ? SecondBonus : 0;
        }
    }

    public int Score(Team t) => QuizData.Questions.Sum(q => PointsFor(t, q) + SpeedBonusFor(t, q)) + t.Bonus.Count;   // the collections are concurrent, so this can be read from a page without the lock

    /// <summary>What the teams may see on their phones: only the questions whose answer has been shown, so nobody learns early whether they were right.</summary>
    public bool IsRevealed(int number) { lock (gate) return State == Phase.Finished || revealed.Contains(number); }

    public int ScoreShown(Team t) => QuizData.Questions.Where(q => IsRevealed(q.Number)).Sum(q => PointsFor(t, q) + SpeedBonusFor(t, q)) + t.Bonus.Count;

    public IReadOnlyList<(Team Team, int Score)> StandingsShown()
    {
        lock (gate) return teams.Values.Select(t => (t, ScoreShown(t))).OrderByDescending(x => x.Item2).ThenBy(x => x.t.Name).ToList();
    }

    /// <summary>How a team did on one question, for its phone once the answer is shown.</summary>
    public (bool Correct, int Points, int Speed) ResultOf(string team, int number)
    {
        lock (gate)
        {
            if (!teams.TryGetValue(team, out var t) || QuizData.Questions.FirstOrDefault(x => x.Number == number) is not { } q) return (false, 0, 0);
            var p = PointsFor(t, q);
            return (p > 0, p, SpeedBonusFor(t, q));
        }
    }

    public IReadOnlyList<(Team Team, int Score)> Standings()
    {
        lock (gate) return teams.Values.Select(t => (t, Score(t))).OrderByDescending(x => x.Item2).ThenBy(x => x.t.Name).ToList();
    }

    // ---- Host ----

    public Guid NightId { get; private set; }

    public void Start()
    {
        lock (gate)
        {
            if (State == Phase.Lobby || NightId == default) { NightId = Guid.NewGuid(); revealed.Clear(); }
            State = Phase.Question; Index = 0; ShowAnswers = false;
        }
        Raise();
    }
    public void Go(int index)
    {
        lock (gate)
        {
            Index = Math.Clamp(index, 0, QuizData.Questions.Length - 1);
            State = Phase.Question;
            ShowAnswers = false;
        }
        Raise();
    }
    public void Lock() { lock (gate) if (State == Phase.Question) State = Phase.Locked; Raise(); }
    public void Unlock() { lock (gate) if (State == Phase.Locked) State = Phase.Question; Raise(); }
    public void Reveal(bool on) { lock (gate) { ShowAnswers = on; if (on) revealed.Add(Current.Number); } Raise(); }

    public void Finish()
    {
        lock (gate) { State = Phase.Finished; ShowAnswers = true; if (NightId == default) NightId = Guid.NewGuid(); }
        RecordNight();
        Raise();
    }

    private void RecordNight()
    {
        try
        {
            var standings = Standings();
            if (standings.Count == 0) return;
            var venue = Venue;
            var results = standings.Select((s, i) => new NightResult(s.Team.Name, s.Score, i + 1)).ToList();
            history.Record(new QuizNight(NightId, time.GetUtcNow(), QuizData.Active.Title, venue.Id, venue.Name, QuizData.Questions.Length, QuizData.MaxPoints + QuizData.Questions.Length, results));
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Could not record the quiz night"); }
    }

    public void SetPoints(string team, int number, int? points)
    {
        lock (gate)
        {
            if (!teams.TryGetValue(team, out var t)) return;
            if (points is null) t.Overrides.TryRemove(number, out _); else t.Overrides[number] = points.Value;
        }
        Raise();
    }

    public void ToggleBonus(string team, int number)
    {
        lock (gate)
        {
            if (!teams.TryGetValue(team, out var t)) return;
            if (!t.Bonus.TryRemove(number, out _)) t.Bonus[number] = true;
        }
        Raise();
    }

    public void RemoveTeam(string team)
    {
        lock (gate)
        {
            teams.Remove(team);
            foreach (var m in members.Where(m => string.Equals(m.Value, team, StringComparison.OrdinalIgnoreCase)).ToList()) members.Remove(m.Key);
        }
        Raise();
    }

    public void Reset()
    {
        lock (gate) { teams.Clear(); members.Clear(); revealed.Clear(); NightId = default; State = Phase.Lobby; Index = 0; ShowAnswers = false; }
        Raise();
    }

    public int MembersIn(string team) { lock (gate) return members.Values.Count(v => string.Equals(v, team, StringComparison.OrdinalIgnoreCase)); }

    private void Raise() { Save(); Changed?.Invoke(); }
}
