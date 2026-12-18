using System.Globalization;

namespace BeerHere.Services;

/// <summary>
/// Text in the user's language. The Swedish text is the key: <c>L["Karta"]</c> gives "Karta" in Swedish and "Map" in English.
/// A text without an English version is shown in Swedish, so a page can be translated bit by bit and nothing ever breaks.
/// The language follows the culture cookie that <c>/language</c> sets (see Program.cs).
/// </summary>
public sealed class Loc
{
    public const string Swedish = "sv";
    public const string English = "en";

    public static bool IsEnglishNow => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == English;

    public string Lang => IsEnglishNow ? English : Swedish;
    public bool IsEnglish => IsEnglishNow;

    public string this[string sv] => Translate(sv);

    public string this[string sv, params object?[] args] => string.Format(CultureInfo.CurrentCulture, Translate(sv), args);

    public static string Translate(string sv) =>
        IsEnglishNow && EnglishTexts.Map.TryGetValue(sv, out var en) ? en : sv;
}
