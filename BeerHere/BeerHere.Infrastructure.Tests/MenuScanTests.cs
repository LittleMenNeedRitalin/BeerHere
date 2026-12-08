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

        Assert.Equal("/meny", links[0]);                  // "meny" in the address comes first, a pdf menu counts
        Assert.Contains("/meny.pdf", links);              // a menu may be a pdf
        Assert.Contains("/drinks/beer", links);
        Assert.DoesNotContain("/om-oss", links);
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

public class BeerPriceTests
{
    [Theory]
    [InlineData("Fatöl 40 cl 79 kr", 79)]
    [InlineData("Pilsner 0,4 l ........ 89:-", 89)]
    [InlineData("Stor stark 59", 59)]                                  // a price at the end of the row, without kr
    [InlineData("Lager 50 cl 99 kr", 79)]                              // counted for 40 cl: 99 * 40 / 50
    [InlineData("Carlsberg\n69 kr", 69)]                               // the price on the row after the name
    [InlineData("Öl 4,5 % 40 cl 75 kr", 75)]                           // the strength is not the price
    [InlineData("Fatöl 33 cl 65,00 kr", 79)]                           // 65 * 40 / 33
    public void An_ordinary_beer_and_its_price_are_found(string text, int expected) =>
        Assert.Equal(expected, MenuText.FindBeerPrice(text)?.Sek);

    [Fact]
    public void The_cheapest_ordinary_beer_is_the_price_and_craft_beer_bottles_and_drinks_do_not_count()
    {
        var menu = """
            Pilsner 40 cl 95 kr
            Fatöl 40 cl 79 kr
            Stor stark 50 cl 89 kr
            IPA 40 cl 69 kr
            Guinness 0,4 l 85 kr
            Flaska öl 33 cl 49 kr
            Gin & Tonic 129 kr
            """;
        var found = MenuText.FindBeerPrice(menu)!;
        Assert.True(found.Sek == 71, "got " + found.Sek + " from: " + found.Evidence);                                   // the 50 cl for 89 kr is the cheapest at 40 cl
        Assert.Contains("Stor stark", found.Evidence);
    }

    [Theory]
    [InlineData("Öppettider 11-23")]
    [InlineData("Ring oss på 08 123 45 67")]
    [InlineData("Vi serverar öl")]                                       // no price
    [InlineData("Fatöl 40 cl 5 kr")]                                     // not a real price
    [InlineData("Champagne 2019 980 kr")]
    [InlineData("")]
    public void Things_that_are_not_a_beer_price_give_nothing(string text) => Assert.Null(MenuText.FindBeerPrice(text));

    [Theory]
    [InlineData(39, PriceTier.Cheap)]
    [InlineData(55, PriceTier.Cheap)]
    [InlineData(69, PriceTier.Normal)]
    [InlineData(80, PriceTier.Dear)]
    [InlineData(95, PriceTier.Dear)]
    public void How_dear_a_bar_is_follows_from_the_price(int sek, PriceTier tier) => Assert.Equal(tier, MenuText.TierOf(sek));

    [Fact]
    public void The_price_survives_a_scan_and_is_shown_for_the_bar_but_not_when_the_site_could_not_be_reached()
    {
        var scan = MenuScan.Create("b", "https://pub.se", MenuScanStatus.Found, "Guinness", DateTimeOffset.UnixEpoch, 79, "Fatöl 40 cl 79 kr");
        Assert.Equal((79, "Fatöl 40 cl 79 kr"), (scan.BeerPrice, scan.PriceEvidence));

        scan.Update("https://pub.se", MenuScanStatus.NotFound, null, DateTimeOffset.UnixEpoch, 400, "x");   // out of range: dropped
        Assert.Null(scan.BeerPrice);
        Assert.Null(scan.PriceEvidence);
    }
}

public class GuestBeerPriceTests
{
    [Fact]
    public void The_middle_price_counts_so_one_joke_price_does_not_move_it_and_old_reports_are_ignored()
    {
        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        BeerPriceReport R(int sek, int daysAgo) => BeerPriceReport.Create("b", BeerHere.Domain.Users.UserId.New(), sek, now.AddDays(-daysAgo));

        Assert.Null(BeerPriceReport.Typical([], now));
        Assert.Equal(79, BeerPriceReport.Typical([R(79, 1)], now));
        Assert.Equal(79, BeerPriceReport.Typical([R(69, 2), R(79, 1), R(250, 0)], now));          // the middle one, not the joke
        Assert.Equal(85, BeerPriceReport.Typical([R(85, 3), R(30, 200)], now));                     // the old one is too old
        Assert.Throws<DomainException>(() => R(5, 0));
        Assert.Throws<DomainException>(() => R(900, 0));
    }

    [Fact]
    public async Task A_guests_price_is_used_where_the_menu_has_none_replaces_their_own_earlier_one_and_the_menu_comes_first()
    {
        await using var app = await TestApp.CreateAsync(s => s.AddSingleton<IMenuFetcher>(new FixedMenu("Fatöl 40 cl 99 kr")));
        var (anna, bosse) = (await app.AddUserAsync("Anna"), await app.AddUserAsync("Bosse"));
        Task<T> Svc<T>(Func<StoutService, Task<T>> f) => app.RunAsync(sp => f(sp.GetRequiredService<StoutService>()));

        var guessed = (await Svc(s => s.BeerPricesAsync(["osm:node/1"])))["osm:node/1"];   // nothing known: an estimate, marked as one
        Assert.True(guessed.Estimated); Assert.Equal(StoutService.DefaultBeerSek, guessed.Sek);

        // the bar's own menu says 99
        await app.RunAsync(sp => sp.GetRequiredService<MenuScanService>().ScanAsync(new MenuTarget("osm:node/1", "Pub", "https://pub.se")));
        var fromMenu = (await Svc(s => s.BeerPricesAsync(["osm:node/1"])))["osm:node/1"];
        Assert.Equal((99, 0, false), (fromMenu.Sek, fromMenu.Reports, fromMenu.FromGuests));

        // a guest says 79, but the menu is the source: it stays 99
        await app.RunAsync(sp => sp.GetRequiredService<StoutService>().ReportBeerPriceAsync(anna, "osm:node/1", "Pub", 79));
        var stays = (await Svc(s => s.BeerPricesAsync(["osm:node/1"])))["osm:node/1"];
        Assert.Equal((99, 0, false), (stays.Sek, stays.Reports, stays.FromGuests));

        // a bar with no menu price gets the guests' price: the middle one, and a guest changing their mind replaces their old report
        Assert.True((await Svc(s => s.BeerPricesAsync(["osm:node/2"])))["osm:node/2"].Estimated);
        await app.RunAsync(sp => sp.GetRequiredService<StoutService>().ReportBeerPriceAsync(anna, "osm:node/2", "Bar", 79));
        var one = (await Svc(s => s.BeerPricesAsync(["osm:node/2"])))["osm:node/2"];
        Assert.Equal((79, 1, true), (one.Sek, one.Reports, one.FromGuests));
        await app.RunAsync(sp => sp.GetRequiredService<StoutService>().ReportBeerPriceAsync(anna, "osm:node/2", "Bar", 89));
        await app.RunAsync(sp => sp.GetRequiredService<StoutService>().ReportBeerPriceAsync(bosse, "osm:node/2", "Bar", 95));
        var two = (await Svc(s => s.BeerPricesAsync(["osm:node/2"])))["osm:node/2"];
        Assert.Equal(2, two.Reports);
        Assert.InRange(two.Sek, 89, 95);

        await Assert.ThrowsAsync<DomainException>(() => app.RunAsync(sp => sp.GetRequiredService<StoutService>().ReportBeerPriceAsync(anna, "osm:node/1", "Pub", 3)));
    }

    private sealed class FixedMenu(string text) : IMenuFetcher
    {
        public Task<MenuFetch> FetchAsync(string website, CancellationToken ct = default) => Task.FromResult(new MenuFetch(true, [text]));
    }
}

public class MenuPdfAndPathTests
{
    private static byte[] Pdf(params string[] lines)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
        var y = 780.0;
        foreach (var line in lines) { page.AddText(line, 12, new UglyToad.PdfPig.Core.PdfPoint(50, y), font); y -= 20; }
        return builder.Build();
    }

    [Fact]
    public void The_text_of_a_pdf_menu_is_read_one_row_per_line_and_the_beer_price_is_found_in_it()
    {
        var text = BeerHere.Infrastructure.Bars.Menus.MenuPdf.Text(Pdf("DRYCKESMENY", "Pilsner 40 cl 79 kr", "Stor stark 50 cl 89 kr", "IPA 40 cl 69 kr", "Guinness 0,4 l 85 kr"))!;

        Assert.Contains("Pilsner 40 cl 79 kr", text);
        var price = MenuText.FindBeerPrice(text);
        Assert.Equal(71, price!.Sek);                                    // the 50 cl for 89 kr counted for 40 cl, and the IPA is not an ordinary beer
        Assert.NotNull(MenuText.FindStout(text));                        // and the Guinness is found too
    }

    [Fact]
    public void Something_that_is_not_a_readable_pdf_is_left_out()
    {
        Assert.Null(BeerHere.Infrastructure.Bars.Menus.MenuPdf.Text("not a pdf"u8.ToArray()));
        Assert.Null(BeerHere.Infrastructure.Bars.Menus.MenuPdf.Text([]));
    }

    [Fact]
    public void A_link_to_a_pdf_menu_is_followed_and_the_usual_addresses_are_guessed_except_the_ones_already_read()
    {
        var site = new Uri("https://pub.se/");
        var links = MenuHtml.MenuLinks("""<a href="/media/dryckesmeny-2026.pdf">Dryckesmeny</a> <a href="/bild.jpg">Meny</a>""", site);
        Assert.Equal(["/media/dryckesmeny-2026.pdf"], links.Select(u => u.AbsolutePath));

        var guesses = MenuHtml.GuessedMenuPages(site, [new Uri("https://pub.se/meny"), new Uri("https://pub.se/Drinks/")]);
        Assert.DoesNotContain(guesses, u => u.AbsolutePath is "/meny" or "/drinks");
        Assert.Contains(guesses, u => u.AbsolutePath == "/dryck");
        Assert.All(guesses, u => Assert.Equal("pub.se", u.Host));
    }
}
