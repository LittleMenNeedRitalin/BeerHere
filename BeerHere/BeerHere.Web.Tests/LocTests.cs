using System.Globalization;
using System.Text.RegularExpressions;
using BeerHere.Services;

namespace BeerHere.Web.Tests;

public class LocTests
{
    private static T InCulture<T>(string ui, Func<T> f)
    {
        var old = CultureInfo.CurrentUICulture;
        try { CultureInfo.CurrentUICulture = new CultureInfo(ui); return f(); }
        finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void Swedish_is_the_text_itself_and_English_comes_from_the_list()
    {
        var loc = new Loc();
        Assert.Equal("Karta", InCulture("sv", () => loc["Karta"]));
        Assert.Equal("Map", InCulture("en", () => loc["Karta"]));
        Assert.True(InCulture("en", () => loc.IsEnglish));
    }

    [Fact]
    public void A_text_without_an_English_version_falls_back_to_Swedish()
    {
        var loc = new Loc();
        Assert.Equal("Något som inte är översatt", InCulture("en", () => loc["Något som inte är översatt"]));
    }

    [Fact]
    public void Arguments_are_filled_in()
    {
        var loc = new Loc();
        Assert.Equal("Logged in as Abbe. ", InCulture("en", () => loc["Inloggad som {0}. ", "Abbe"]));
        Assert.Equal("Inloggad som Abbe. ", InCulture("sv", () => loc["Inloggad som {0}. ", "Abbe"]));
    }

    [Fact]
    public void Every_translation_is_filled_in_and_keeps_its_placeholders()
    {
        foreach (var (sv, en) in EnglishTexts.Map)
        {
            Assert.False(string.IsNullOrWhiteSpace(en), $"empty translation for «{sv}»");
            var ph = (string s) => Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToList();
            Assert.Equal(ph(sv), ph(en));
        }
    }
}
