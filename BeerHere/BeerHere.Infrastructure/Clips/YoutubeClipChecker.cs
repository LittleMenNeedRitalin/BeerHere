using System.Text.Json;
using BeerHere.Application.Clips;

namespace BeerHere.Infrastructure.Clips;

/// <summary>Asks YouTube's own "oEmbed" page about a film: it answers 200 with the title for a film that may be shown in other sites' players, 401 for one that may not, and 404 for one that does not exist.</summary>
internal sealed class YoutubeClipChecker(IHttpClientFactory http) : IClipChecker
{
    public const string ClientName = "clipcheck";

    public async Task<ClipCheck> CheckAsync(string provider, string externalId, CancellationToken ct = default)
    {
        if (provider != "youtube") return new ClipCheck(false, false, null);
        try
        {
            var url = "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString("https://www.youtube.com/watch?v=" + externalId);
            using var response = await http.CreateClient(ClientName).GetAsync(url, ct);
            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                return new ClipCheck(true, true, doc.RootElement.TryGetProperty("title", out var t) ? t.GetString() : null);
            }
            return response.StatusCode == System.Net.HttpStatusCode.NotFound ? new ClipCheck(false, false, null) : new ClipCheck(true, false, null);   // 401, 403: it is there, but not for other players
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            return new ClipCheck(false, false, null);
        }
    }
}
