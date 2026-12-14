using Microsoft.Extensions.Configuration;
using BeerHere.Quiz;

namespace BeerHere.Web.Tests;

public class QuizTests
{
    private static QuizQuestion Q(string answer, params string[] accepted) => new(1, 1, "Artist", answer, accepted, []);

    [Theory]
    [InlineData("Wu-Tang Clan", true)]
    [InlineData("wutang", true)]
    [InlineData("Wu Tgn Cln", false)]

    //Hejhop
    public void Normal_mode_forgives_little(string typed, bool ok) =>
        Assert.Equal(ok, QuizData.IsCorrect(Q("Wu-Tang Clan", "wu tang clan", "wutang"), typed));

    [Theory]
    [InlineData("Wu Tag Clan")]          // missing letter
    [InlineData("Wu Tnag Clan")]         // swapped letters
    [InlineData("Wutangclan")]           // missing spaces
    [InlineData("Wu Tang Klan")]         // c/k
    public void Lenient_mode_forgives_dyslexic_slips(string typed) =>
        Assert.True(QuizData.IsCorrect(Q("Wu-Tang Clan", "wu tang clan"), typed, lenient: true));

    [Theory]
    [InlineData("Dead Pruple", "Deep Purple")]
    [InlineData("Rolin Stons", "The Rolling Stones")]
    [InlineData("Whitny Hjuston", "Whitney Houston")]
    [InlineData("Stereo Luv", "Stereo Love")]
    public void Lenient_mode_accepts_misspelt_names(string typed, string answer) =>
        Assert.True(QuizData.IsCorrect(Q(answer, answer), typed, lenient: true));

    [Theory]
    [InlineData("Queen", "Kiss")]
    [InlineData("Journey", "Darin")]
    [InlineData("Texas", "Wales")]
    [InlineData("Al Green", "Bob Dylan")]
    public void Lenient_mode_still_rejects_other_answers(string answer, string typed) =>
        Assert.False(QuizData.IsCorrect(Q(answer, answer), typed, lenient: true));

    [Theory]
    [InlineData("https://open.spotify.com/track/1oYYd2gnWZYrt89EBXdFiO?si=abc", "1oYYd2gnWZYrt89EBXdFiO")]
    [InlineData("spotify:track:1oYYd2gnWZYrt89EBXdFiO", "1oYYd2gnWZYrt89EBXdFiO")]
    [InlineData("1oYYd2gnWZYrt89EBXdFiO", "1oYYd2gnWZYrt89EBXdFiO")]
    [InlineData("hej", null)]
    public void Parses_spotify_tracks(string text, string? id) => Assert.Equal(id, QuizData.ParseTrack(text));

    [Fact]
    public void Library_saves_and_tidies_a_quiz()
    {
        var path = Path.Combine(Path.GetTempPath(), "quizlib-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Quiz:LibraryFile"] = path }).Build();
        var lib = new QuizLibrary(cfg);
        var saved = lib.Save(new QuizDefinition("abc", "  Mitt quiz ", null, [new(5, "Runda", "")],
            [new(9, 5, "Vem?", "Queen", [], ["https://open.spotify.com/track/1oYYd2gnWZYrt89EBXdFiO", "skräp"], 1)]));

        Assert.Equal("Mitt quiz", saved.Title);
        Assert.Equal(1, saved.Questions[0].Number);
        Assert.Equal(1, saved.Questions[0].Round);
        Assert.Equal(["queen"], saved.Questions[0].Accepted.Select(a => a.ToLowerInvariant()));
        Assert.Equal(["1oYYd2gnWZYrt89EBXdFiO"], saved.Questions[0].Tracks);

        var again = new QuizLibrary(cfg);   // read back from the file
        Assert.Equal("Mitt quiz", again.Get("abc")!.Title);
        Assert.Equal(2, again.All().Count);
        Assert.Throws<InvalidOperationException>(() => lib.Save(QuizData.Builtin with { Title = "x" }));
        File.Delete(path);
    }

    [Fact]
    public void Hub_runs_the_selected_quiz_and_dyslexia_mode_changes_marking()
    {
        var lib = new QuizLibrary();
        lib.Save(new QuizDefinition("t1", "Test", null, [new(1, "R", "")], [new(1, 1, "Vem?", "Deep Purple", ["deep purple"], [], 1)]));
        var hub = new QuizHub(library: lib);
        try
        {
            hub.SelectQuiz("t1");
            hub.SetLenient(false);
            var user = Guid.NewGuid();
            hub.Join(user, "Lag 1");
            hub.Start();
            hub.Answer(user, "Dead Pruple");
            var team = hub.Standings()[0].Team;
            Assert.Equal(0, hub.Score(team));
            hub.SetTeamLenient("Lag 1", true);
            Assert.Equal(1, hub.Score(team));
            hub.SetTeamLenient("Lag 1", false);
            hub.SetLenient(true);
            Assert.Equal(1, hub.Score(team));
            Assert.Single(QuizData.Questions);
        }
        finally { QuizData.Activate(QuizData.Builtin); }
    }
}

public class VenueTests
{
    [Fact]
    public void Clean_rejects_anything_that_could_break_out_of_a_style_attribute()
    {
        var v = new Venue("x", "Bar", "", "A", "B", "red; background:url(x)", "#12345", "#ABCDEF", "evil; font", "data:image/svg+xml;base64,AAAA").Clean();
        Assert.Equal(Venue.Default.Background, v.Background);
        Assert.Equal(Venue.Default.Text, v.Text);
        Assert.Equal("#abcdef", v.Accent);
        Assert.Equal("jost", v.Font);
        Assert.Null(v.Logo);
        Assert.DoesNotContain("url(", v.Style());
    }

    [Fact]
    public void Library_has_two_presets_and_keeps_made_venues()
    {
        var path = Path.Combine(Path.GetTempPath(), "venues-" + Guid.NewGuid().ToString("N") + ".json");
        var cfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Quiz:VenueFile"] = path }).Build();
        var lib = new VenueLibrary(cfg);
        Assert.Equal(2, lib.All().Count);
        
        lib.Save(Venue.Default with { Id = "pub1", Name = "Pub Ett", BuiltIn = false });
        Assert.Equal("Pub Ett", new VenueLibrary(cfg).Get("pub1").Name);
        Assert.Throws<InvalidOperationException>(() => lib.Save(Venue.Riggan));
        Assert.Equal(Venue.DefaultId, lib.Get("finns-inte").Id);
        File.Delete(path);
    }
}

public class DyslexiaDefaultTests
{
    [Fact]
    public void Dyslexia_mode_is_on_by_default_and_understands_the_words()
    {
        var hub = new QuizHub();
        Assert.True(hub.Lenient);
        var strokes = QuizData.Builtin.Questions.First(q => q.Answer == "The Strokes");
        foreach (var typed in new[] { "the strokkes", "Strokes", "da strouks", "The Strokess" })
            Assert.True(QuizData.IsCorrect(strokes, typed, hub.Lenient), typed);
        Assert.False(QuizData.IsCorrect(strokes, "The Stones", hub.Lenient));
    }
}

public class SpeedAndHistoryTests
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 12, 20, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }

    private static (QuizHub Hub, QuizHistory History, Clock Clock, Guid A, Guid B, Guid C) Night()
    {
        var lib = new QuizLibrary();
        lib.Save(new QuizDefinition("sp1", "Fart", null, [new(1, "R", "")], [new(1, 1, "Vem?", "Queen", ["queen"], [], 1), new(2, 1, "Vem?", "Kiss", ["kiss"], [], 1)]));
        var history = new QuizHistory();
        var clock = new Clock();
        var hub = new QuizHub(library: lib, history: history, time: clock);
        hub.SelectQuiz("sp1");
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        hub.Join(a, "Snabba"); hub.Join(b, "Medel"); hub.Join(c, "Fel");
        hub.Start();
        return (hub, history, clock, a, b, c);
    }

    [Fact]
    public void Fastest_correct_teams_get_speed_points_and_wrong_answers_none()
    {
        var (hub, _, clock, a, b, c) = Night();
        try
        {
            hub.Answer(c, "Abba"); clock.Now = clock.Now.AddSeconds(1);   // wrong, but first
            hub.Answer(a, "Queen"); clock.Now = clock.Now.AddSeconds(2);
            hub.Answer(b, "Queen");
            var teams = hub.Standings().ToDictionary(s => s.Team.Name, s => s.Team);
            Assert.Equal(1 + QuizHub.FirstBonus, hub.Score(teams["Snabba"]));
            Assert.Equal(1 + QuizHub.SecondBonus, hub.Score(teams["Medel"]));
            Assert.Equal(0, hub.Score(teams["Fel"]));
            hub.SetSpeedBonus(false);
            Assert.Equal(1, hub.Score(teams["Snabba"]));
        }
        finally { QuizData.Activate(QuizData.Builtin); }
    }

    [Fact]
    public void Phones_only_count_questions_whose_answer_has_been_shown()
    {
        var (hub, _, _, a, _, _) = Night();
        try
        {
            hub.Answer(a, "Queen");
            var team = hub.Standings().First(s => s.Team.Name == "Snabba").Team;
            Assert.Equal(0, hub.ScoreShown(team));       // not revealed yet: nobody learns early
            hub.Reveal(true);
            Assert.True(hub.ScoreShown(team) > 0);
            Assert.True(hub.ResultOf("Snabba", 1).Correct);
        }
        finally { QuizData.Activate(QuizData.Builtin); }
    }

    [Fact]
    public void Finishing_writes_the_night_once_and_builds_a_table()
    {
        var (hub, history, _, a, b, _) = Night();
        try
        {
            hub.Answer(a, "Queen"); hub.Answer(b, "Abba");
            hub.Finish(); hub.Finish();
            var night = Assert.Single(history.All());
            Assert.Equal("Fart", night.QuizTitle);
            Assert.Equal("Snabba", night.Results[0].Team);
            Assert.Equal(1, night.Results[0].Rank);
            var table = history.Table();
            Assert.Equal("Snabba", table[0].Team);
            Assert.Equal(1, table[0].Wins);
        }
        finally { QuizData.Activate(QuizData.Builtin); }
    }
}
