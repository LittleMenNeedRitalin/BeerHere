using BeerHere.Application.Bars;
using BeerHere.Application.Stout;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

public sealed class BarProfileTests
{
    // what the menu PDFs of Riggan said when they were read
    private const string FoodMenu = "SORBET ROYALE • 95\nCitronsorbet och bubbel\nPIMIENTOS DE PADRÓN • 75\nLime och havsalt.\nDUBBEL CHEESEBURGARE • 195\n200g kött, saltgurka, gul lök, ketchup och senap\nKÖTTBULLAR • 200\nPotatispuré. gräddsås, pressgurka och rårörda lingon.\nKLASSISKA RÅBIFF \nhalv / HEL • 150 / 270\nKapris, rödbetor\nPOMMES-KORG • 85\nVi är kontantfria, alla priser är i SEK.";
    private const string MovieMenu = "ÖL                                        ST        HINK (4FL)\nEstrella Damm                        ◊ 92 SEK/ST         ◊ 360 SEK\nDaura Damm                           ◊ 92 SEK/ST         ◊ 360 SEK\nShip full of IPA                         ◊ 98 SEK/ST           ◊ 385 SEK\nBriska Päroncider                      ◊ 90 SEK/ST                ◊ 355 SEK\nOSCARSMENYN • 400 SEK •   330 SEK\nHALLOUMI-\nBURGARE \n• 195 SEK";

    [Fact]
    public void The_rows_of_a_menu_are_read_with_their_prices()
    {
        var items = BarMenuParser.Parse([FoodMenu, MovieMenu]);

        Assert.Contains(items, i => i.Name == "DUBBEL CHEESEBURGARE" && i.Sek == 195);
        Assert.Contains(items, i => i.Name == "KÖTTBULLAR" && i.Sek == 200);
        Assert.Contains(items, i => i.Name == "POMMES-KORG" && i.Sek == 85);
        Assert.Contains(items, i => i.Name == "Estrella Damm" && i.Sek == 92);
        Assert.Contains(items, i => i.Name == "Ship full of IPA" && i.Sek == 98);
        Assert.Contains(items, i => i.Name == "OSCARSMENYN" && i.Sek == 400);
        Assert.DoesNotContain(items, i => i.Name.Contains("kontantfria"));
        Assert.Equal(items.Count, items.Select(i => (i.Name.ToLowerInvariant(), i.Sek)).Distinct().Count());   // a row is kept once
    }

    [Fact]
    public void Riggan_is_known_by_its_place_on_the_map_and_its_menu_pdf_on_another_host_is_followed()
    {
        Assert.Equal("osm:node/1814837305", KnownBars.Riggan.BarId);
        Assert.StartsWith("https://riggansthlm.se", KnownBars.Riggan.Website);

        var page = new Uri("https://riggansthlm.se/");
        var html = "<a href=\"https://static.thatsup.website/217/89400/BIOmeny_web.pdf?v=1\">Biomeny</a><a href=\"https://www.instagram.com/riggansthlm/\">Instagram</a><a href=\"/galleri\">Galleri</a>";
        var links = MenuHtml.MenuLinks(html, page);
        Assert.Contains(links, l => l.Host == "static.thatsup.website" && l.AbsolutePath.EndsWith(".pdf"));
        Assert.DoesNotContain(links, l => l.Host.Contains("instagram"));      // other sites are still left alone
    }

    [Fact]
    public void The_price_of_a_beer_is_found_in_the_menu_of_Riggan()
    {
        var price = BeerHere.Domain.Stout.MenuText.FindBeerPrice(MovieMenu);
        Assert.NotNull(price);
        Assert.InRange(price!.Sek, 80, 110);
    }
}
