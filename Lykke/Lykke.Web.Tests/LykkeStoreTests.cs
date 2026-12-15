using Lykke.Web;
using Microsoft.Extensions.Configuration;

namespace Lykke.Web.Tests;

public class LykkeStoreTests
{
    private static LykkeEvent Ev(string date = "2026-12-19", string title = "Joel Amrén", string link = "", string kind = "concert", string time = "20:00", string id = "") =>
        new(id, date, time, kind, title, "text", link);

    private static LykkeLive Live(params LykkeEvent[] events) => new(new LykkeBanner(false, "", ""), [.. events]);

    private static IConfiguration Config(string file, string key = "") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Lykke:ContentFile"] = file, ["Lykke:AdminKey"] = key }).Build();

    [Fact]
    public void Events_are_sorted_by_date_then_time()
    {
        var clean = LykkeStore.Clean(Live(Ev("2026-12-20", "B"), Ev("2026-12-19", "Late", time: "21:00"), Ev("2026-12-19", "Early", time: "19:00")));
        Assert.Equal(["Early", "Late", "B"], clean.Events.Select(e => e.Title));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>")]
    [InlineData("//evil.example/x")]
    [InlineData("ftp://example.com")]
    [InlineData("not a link")]
    public void Unsafe_links_are_dropped(string link) =>
        Assert.Equal("", Assert.Single(LykkeStore.Clean(Live(Ev(link: link))).Events).Link);

    [Fact]
    public void Https_links_are_kept() =>
        Assert.StartsWith("https://example.com", Assert.Single(LykkeStore.Clean(Live(Ev(link: "https://example.com/tickets"))).Events).Link);

    [Theory]
    [InlineData("", "Title")]
    [InlineData("2026-13-40", "Title")]
    [InlineData("19/12/2026", "Title")]
    [InlineData("2026-12-19", "   ")]
    public void Rows_without_a_real_date_or_a_title_are_skipped(string date, string title) =>
        Assert.Empty(LykkeStore.Clean(Live(Ev(date, title))).Events);

    [Fact]
    public void Bad_time_becomes_empty_and_unknown_kind_becomes_event()
    {
        var e = Assert.Single(LykkeStore.Clean(Live(Ev(time: "25:99", kind: "hack"))).Events);
        Assert.Equal("", e.Time);
        Assert.Equal("event", e.Kind);
    }

    [Fact]
    public void Long_text_is_cut_and_the_count_is_capped()
    {
        var many = Enumerable.Range(0, 150).Select(i => Ev(title: "T" + i)).ToArray();
        Assert.Equal(LykkeStore.MaxEvents, LykkeStore.Clean(Live(many)).Events.Count);
        var long80 = Assert.Single(LykkeStore.Clean(Live(Ev(title: new string('x', 500)))).Events);
        Assert.Equal(80, long80.Title.Length);
    }

    [Fact]
    public void Odd_ids_are_replaced()
    {
        var e = Assert.Single(LykkeStore.Clean(Live(Ev(id: "../../etc"))).Events);
        Assert.True(e.Id.All(char.IsLetterOrDigit));
    }

    [Fact]
    public void Banner_link_is_checked_too()
    {
        var clean = LykkeStore.Clean(new LykkeLive(new LykkeBanner(true, "Stängt fredag", "javascript:1"), []));
        Assert.True(clean.Banner.On);
        Assert.Equal("", clean.Banner.Link);
    }

    [Fact]
    public void Editing_is_off_without_a_key_and_the_key_must_match()
    {
        Assert.False(new LykkeStore(Config("")).KeyMatches("anything"));
        var short8 = new LykkeStore(Config("", "short"));
        Assert.False(short8.CanEdit);
        var store = new LykkeStore(Config("", "a-long-secret"));
        Assert.True(store.CanEdit);
        Assert.True(store.KeyMatches("a-long-secret"));
        Assert.False(store.KeyMatches("a-long-secreT"));
        Assert.False(store.KeyMatches(""));
        Assert.False(store.KeyMatches(null));
    }

    [Fact]
    public void Saved_content_survives_a_restart()
    {
        var file = Path.Combine(Path.GetTempPath(), "lykke-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new LykkeStore(Config(file, "a-long-secret")).Save(new LykkeLive(new LykkeBanner(true, "Hej", ""), [Ev(title: "Noel Zero")]));
            var again = new LykkeStore(Config(file, "a-long-secret")).Get();
            Assert.True(again.Banner.On);
            Assert.Equal("Noel Zero", Assert.Single(again.Events).Title);
        }
        finally { File.Delete(file); }
    }
}
