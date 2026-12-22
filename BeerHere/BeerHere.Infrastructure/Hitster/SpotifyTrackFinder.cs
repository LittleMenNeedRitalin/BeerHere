using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BeerHere.Application.Hitster;
using Microsoft.Extensions.Options;

namespace BeerHere.Infrastructure.Hitster;

public sealed class SpotifyOptions
{
    public const string SectionName = "Spotify";
    /// <summary>From a free app at developer.spotify.com. Set as server settings (Spotify__ClientId, Spotify__ClientSecret), never in the code.</summary>
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
}

/// <summary>Searches Spotify's catalogue with the app's own keys (no login, no personal data). Never logs the keys or the token.</summary>
internal sealed class SpotifyTrackFinder(IHttpClientFactory http, IOptions<SpotifyOptions> options, TimeProvider clock) : ISpotifyTrackFinder
{
    public const string ClientName = "spotify";
    private static readonly TimeSpan MinGap = TimeSpan.FromMilliseconds(150);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenUntil;
    private DateTimeOffset _last;

    public bool Configured => !string.IsNullOrWhiteSpace(options.Value.ClientId) && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    public async Task<IReadOnlyList<SpotifyCandidate>> SearchAsync(string artist, string title, CancellationToken ct = default)
    {
        if (!Configured) return [];
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _last + MinGap - clock.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            try { return await SearchOnceAsync(artist, title, retryToken: true, ct); }
            finally { _last = clock.GetUtcNow(); }
        }
        finally { _gate.Release(); }
    }

    private async Task<IReadOnlyList<SpotifyCandidate>> SearchOnceAsync(string artist, string title, bool retryToken, CancellationToken ct)
    {
        var token = await TokenAsync(ct);
        var q = $"track:\"{Clean(title)}\" artist:\"{Clean(artist)}\"";
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/search?type=track&limit=10&market=SE&q=" + Uri.EscapeDataString(q));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try { response = await http.CreateClient(ClientName).SendAsync(request, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { throw new SpotifyUnavailableException("Det gick inte att nå Spotify."); }
        using (response)
        {
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new SpotifyBusyException(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(30));
            if (response.StatusCode == HttpStatusCode.Unauthorized && retryToken)
            {
                _token = null;
                return await SearchOnceAsync(artist, title, retryToken: false, ct);
            }
            if (!response.IsSuccessStatusCode) throw new SpotifyUnavailableException($"Spotify svarade {(int)response.StatusCode}.");
            try
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                var list = new List<SpotifyCandidate>();
                foreach (var item in doc.RootElement.GetProperty("tracks").GetProperty("items").EnumerateArray())
                {
                    var album = item.GetProperty("album");
                    int? year = null;
                    if (album.TryGetProperty("release_date", out var rd) && rd.GetString() is { Length: >= 4 } date && int.TryParse(date[..4], out var y)) year = y;
                    list.Add(new SpotifyCandidate(
                        item.GetProperty("id").GetString() ?? "",
                        item.GetProperty("name").GetString() ?? "",
                        item.GetProperty("artists").EnumerateArray().Select(a => a.GetProperty("name").GetString() ?? "").ToList(),
                        album.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "",
                        year));
                }
                return list.Where(c => c.Id.Length == 22).ToList();
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { throw new SpotifyUnavailableException("Spotify svarade på ett oväntat sätt."); }
        }
    }

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        if (_token is not null && clock.GetUtcNow() < _tokenUntil) return _token;
        var o = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://accounts.spotify.com/api/token") { Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.ClientId}:{o.ClientSecret}")));
        HttpResponseMessage response;
        try { response = await http.CreateClient(ClientName).SendAsync(request, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { throw new SpotifyUnavailableException("Det gick inte att nå Spotify."); }
        using (response)
        {
            if (!response.IsSuccessStatusCode) throw new SpotifyUnavailableException(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized ? "Spotify tog inte emot nycklarna. Kontrollera Client ID och Secret." : $"Spotify svarade {(int)response.StatusCode}.");
            try
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                _token = doc.RootElement.GetProperty("access_token").GetString() ?? throw new SpotifyUnavailableException("Spotify gav ingen nyckel.");
                _tokenUntil = clock.GetUtcNow().AddSeconds(Math.Max(60, doc.RootElement.GetProperty("expires_in").GetInt32() - 60));
                return _token;
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { throw new SpotifyUnavailableException("Spotify svarade på ett oväntat sätt."); }
        }
    }

    private static string Clean(string text) => text.Replace("\"", " ").Trim();
}
