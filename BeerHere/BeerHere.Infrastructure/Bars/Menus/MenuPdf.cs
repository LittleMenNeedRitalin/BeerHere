using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace BeerHere.Infrastructure.Bars.Menus;

/// <summary>The text of a menu that is a PDF, one row of the page per line so that a beer and its price stay together.</summary>
internal static class MenuPdf
{
    public const int MaxPages = 8;
    public const int MaxChars = 200_000;

    public static string? Text(byte[] pdf)
    {
        try
        {
            using var document = PdfDocument.Open(pdf);
            var text = new StringBuilder();
            foreach (var page in document.GetPages().Take(MaxPages))
            {
                text.AppendLine(ContentOrderTextExtractor.GetText(page));
                if (text.Length > MaxChars) break;
            }
            return text.Length == 0 ? null : text.ToString();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;   // not a PDF we can read (scanned pictures, a password): the page is left out
        }
    }
}
