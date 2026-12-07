using System.Net;
using BeerHere.Application.Bars;
using BeerHere.Application.Stout;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Stout;
using BeerHere.Infrastructure.Bars.Menus;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public class MenuScanTests
{
    [Theory]
    [InlineData("Dryck: Guinness 0,4 l 79 kr, Pilsner 59 kr", true)]
    [InlineData("Vi tappar bland annat GUINNESS och Kilkenny", true)]
    [InlineData("Murphy's Irish Stout", true)]
    [InlineData("Imperial stout från ett litet bryggeri", true)]
    [InlineData("Pilsner, IPA, lager och cider", false)]
    [InlineData("Guinnesses rekordbok", false)]   // not the word itself
    [InlineData("", false)]
    public void Stout_is_found_in_a_menu_text(string text, bool found) =>
        Assert.Equal(found, MenuText.FindStout(text) is not null);

    [Fact]
    public void The_evidence_is_the_words_around_the_match()
    {
        var text = new string('x', 100) + " Guinness 0,4 l 79 kr " + new string('y', 100);
        var evidence = MenuText.FindStout(text)!;
        Assert.Contains("Guinness 0,4 l 79 kr", evidence);
        Assert.True(evidence.Length < 140);
    }

    [Fact]
    public void Text_leaves_out_scripts_styles_and_tags()
    {
        var text = MenuHtml.Text("<html><head><style>.a{color:red}</style><script>var guinness = 1;</script></head><body><h1>Meny</h1><p>Pilsner &amp; <b>IPA</b></p><!-- stout --></body></html>");
        Assert.Equal("Meny\nPilsner & IPA", text);   // each block of the page is a row of its own
        Assert.Null(MenuText.FindStout(text));
    }

    [Fact]
    public void Only_menu_like_links_on_the_same_site_are_followed()
    {
        var html = """
            <a href="/meny">Vår meny</a> <a href="/om-oss">Om oss</a> <a href="https://annat.se/meny">Annan</a>
            <a href="/drinks/beer">Beer</a> <a href="/meny.pdf">PDF</a> <a href="#top">Upp</a> <a href="mailto:a@b.se">Mejl</a>
            <a href="/kontakt">Mat och dryck</a>
            """;
        var links = MenuHtml.MenuLinks(html, new Uri("https://bar.se/"), 3).Select(u => u.AbsolutePath).ToList();

        Assert.Equal("/meny", links[0]);                  // "meny" in the address comes first
        Assert.Contains("/drinks/beer", links);
        Assert.Contains("/kontakt", links);               // the label says food and drink
        Assert.DoesNotContain("/om-oss", links);
        Assert.DoesNotContain("/meny.pdf", links);
        Assert.Equal(3, links.Count);
    }

    [Theory]
    [InlineData("", "/meny", true)]
    [InlineData("User-agent: *\nDisallow: /", "/meny", false)]
    [InlineData("User-agent: *\nDisallow: /admin\nDisallow: /privat/", "/meny", true)]
    [InlineData("User-agent: *\nDisallow: /admin\nDisallow: /privat/", "/privat/x", false)]
    [InlineData("User-agent: *\nDisallow: /\nAllow: /meny", "/meny", true)]            // the longer rule wins
    [InlineData("User-agent: *\nDisallow: /*.pdf$", "/a/meny.pdf", false)]
    [InlineData("User-agent: *\nDisallow: /*.pdf$", "/a/meny.pdf.html", true)]
    [InlineData("User-agent: BeerHereMenuCheck\nDisallow: /\n\nUser-agent: *\nDisallow:", "/meny", false)]   // our own name is named
    [InlineData("User-agent: googlebot\nDisallow: /\n\nUser-agent: *\nDisallow:", "/meny", true)]
    [InlineData("User-agent: *\nDisallow:", "/meny", true)]
    public void Robots_txt_is_obeyed(string robots, string path, bool allowed) =>
        Assert.Equal(allowed, MenuHtml.RobotsAllow(robots, "BeerHereMenuCheck", path));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("93.184.216.34", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.10", false)]
    [InlineData("169.254.169.254", false)]   // cloud metadata
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2606:4700:4700::1111", true)]
    public void Only_public_addresses_may_be_visited(string address, bool allowed) =>
        Assert.Equal(allowed, PublicAddress.IsPublic(IPAddress.Parse(address)));

    private sealed class FakeFetcher(Func<string, MenuFetch> answer) : IMenuFetcher
    {
        public List<string> Asked { get; } = [];
        public Task<MenuFetch> FetchAsync(string website, CancellationToken ct = default) { Asked.Add(website); return Task.FromResult(answer(website)); }
    }

    private static async Task Scan(TestApp app, Func<MenuScanService, StoutService, Task> action) =>
        await app.RunAsync(sp => action(sp.GetRequiredService<MenuScanService>(), sp.GetRequiredService<StoutService>()));

    private static Task<T> Scan<T>(TestApp app, Func<MenuScanService, StoutService, Task<T>> action) =>
        app.RunAsync(sp => action(sp.GetRequiredService<MenuScanService>(), sp.GetRequiredService<StoutService>()));

    [Fact]
    public async Task A_menu_that_mentions_guinness_makes_the_bar_a_stout_bar_and_is_not_looked_at_again_for_a_month()
    {
        var fetcher = new FakeFetcher(site => site.Contains("pub") ? new MenuFetch(true, ["Hem", "Dryck: Guinness 79 kr"]) : new MenuFetch(true, ["Bara läsk"]));
        await using var app = await TestApp.CreateAsync(s => s.AddSingleton<IMenuFetcher>(fetcher));
        var pub = new MenuTarget("osm:node/1", "Pubben", "https://pub.se");
        var cafe = new MenuTarget("osm:node/2", "Caféet", "https://cafe.se");

        Assert.True(await Scan(app, (m, _) => m.ScanAsync(pub)));
        Assert.True(await Scan(app, (m, _) => m.ScanAsync(cafe)));

        var bars = await Scan(app, (_, s) => s.StoutBarsAsync(["osm:node/1", "osm:node/2"]));
        Assert.Equal(1, bars["osm:node/1"]);
        Assert.False(bars.ContainsKey("osm:node/2"));
        var evidence = await Scan(app, (_, s) => s.MenuEvidenceAsync(["osm:node/1", "osm:node/2"]));
        Assert.Contains("Guinness 79 kr", evidence["osm:node/1"]);

        // a week later nothing is fetched, after a month it is
        app.Clock.Advance(TimeSpan.FromDays(7));
        Assert.False(await Scan(app, (m, _) => m.ScanAsync(pub)));
        app.Clock.Advance(TimeSpan.FromDays(24));
        Assert.True(await Scan(app, (m, _) => m.ScanAsync(pub)));
        Assert.Equal(["https://pub.se", "https://cafe.se", "https://pub.se"], fetcher.Asked);
    }

    [Fact]
    public async Task A_site_that_cannot_be_reached_is_tried_again_after_a_week_and_never_counts_as_stout()
    {
        var up = false;
        var fetcher = new FakeFetcher(_ => up ? new MenuFetch(true, ["Guinness"]) : new MenuFetch(false, []));
        await using var app = await TestApp.CreateAsync(s => s.AddSingleton<IMenuFetcher>(fetcher));
        var target = new MenuTarget("osm:node/1", "Pubben", "https://pub.se");

        await Scan(app, (m, _) => m.ScanAsync(target));
        Assert.Empty(await Scan(app, (_, s) => s.StoutBarsAsync(["osm:node/1"])));

        up = true;
        app.Clock.Advance(TimeSpan.FromDays(8));
        Assert.True(await Scan(app, (m, _) => m.ScanAsync(target)));
        Assert.Single(await Scan(app, (_, s) => s.StoutBarsAsync(["osm:node/1"])));
    }

    [Fact]
    public async Task A_menu_hit_and_people_who_confirm_it_add_up_to_the_larger_of_the_two()
    {
        var fetcher = new FakeFetcher(_ => new MenuFetch(true, ["Guinness"]));
        await using var app = await TestApp.CreateAsync(s => s.AddSingleton<IMenuFetcher>(fetcher));
        var me = await app.AddUserAsync("Abbe");

        await Scan(app, (m, _) => m.ScanAsync(new MenuTarget("osm:node/1", "Pubben", "https://pub.se")));
        await Scan(app, (_, s) => s.ReportStoutAsync(me, "osm:node/1", "Pubben", 59.3, 18.0));
        await Scan(app, (_, s) => s.ReportStoutAsync(me, "osm:node/1", "Pubben", 59.3, 18.0));

        Assert.Equal(2, (await Scan(app, (_, s) => s.StoutBarsAsync(["osm:node/1"])))["osm:node/1"]);
    }
}
