using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using BeerHere.Application.Stout;
using BeerHere.Domain.Stout;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;

namespace BeerHere.Infrastructure.Bars.Menus;

/// <summary>Bars wait here for their website to be looked at. A full queue drops new ones, since they will be queued again next time someone looks at the map.</summary>
internal sealed class MenuScanQueue : IMenuScanQueue
{
    public const int Capacity = 2000;
    private readonly Channel<MenuTarget> _channel = Channel.CreateBounded<MenuTarget>(new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = false });
    private readonly HashSet<string> _queued = [];

    public ChannelReader<MenuTarget> Reader => _channel.Reader;

    public int Pending { get { lock (_queued) return _queued.Count; } }

    public void Enqueue(IEnumerable<MenuTarget> targets)
    {
        foreach (var t in targets)
        {
            lock (_queued) { if (!_queued.Add(t.BarId)) continue; }   // already waiting
            if (!_channel.Writer.TryWrite(t)) lock (_queued) _queued.Remove(t.BarId);
        }
    }

    public void Done(string barId) { lock (_queued) _queued.Remove(barId); }
}

public sealed class MenuScanOptions
{
    public const string SectionName = "MenuScan";
    public bool Enabled { get; set; } = true;
    /// <summary>The least time between two requests to the same website.</summary>
    public int SecondsBetweenRequests { get; set; } = 2;
}

/// <summary>Takes the bars from the queue one at a time and looks at their websites, slowly.</summary>
internal sealed class MenuScanWorker(MenuScanQueue queue, IServiceScopeFactory scopes, ILogger<MenuScanWorker> logger) : BackgroundService
{
    /// <summary>Several sites at once. Each site is still visited slowly, since every website has its own turn-taking.</summary>
    private const int Workers = 4;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(() => WorkAsync(stoppingToken), stoppingToken)));

    private async Task WorkAsync(CancellationToken stoppingToken)
    {
        await foreach (var target in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var fetched = await scope.ServiceProvider.GetRequiredService<MenuScanService>().ScanAsync(target, stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Could not look at the menu of {Bar}", target.Name); }
            finally { queue.Done(target.BarId); }
        }
    }
}

/// <summary>Reads a bar's front page and up to three menu-like pages on the same site. Obeys robots.txt, goes slowly and never talks to the local network.</summary>
internal sealed class WebMenuFetcher(IHttpClientFactory httpFactory, IMemoryCache cache, Microsoft.Extensions.Options.IOptions<MenuScanOptions> options) : IMenuFetcher
{
    public const string ClientName = "menuscan";
    public const string Agent = "BeerHereMenuCheck";
    private const int MaxBytes = 1_000_000;
    private const int MaxPages = 6;

    private static readonly Dictionary<string, SemaphoreSlim> HostLocks = [];
    private static readonly Dictionary<string, DateTime> LastRequest = [];

    public async Task<MenuFetch> FetchAsync(string website, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(website, UriKind.Absolute, out var first) || first.Scheme is not ("http" or "https")) return new MenuFetch(false, []);

        var texts = new List<string>();
        var read = new List<Uri> { first };
        var front = await GetPageAsync(first, ct);
        if (!front.Ok) return new MenuFetch(false, []);
        texts.Add(front.Text);

        // the front page often has no drinks at all, so the pages that look like a menu (and menus that are PDFs) are read too
        foreach (var link in MenuHtml.MenuLinks(front.Raw, first, MaxPages - 1))
        {
            var page = await GetPageAsync(link, ct);
            read.Add(link);
            if (page.Ok) texts.Add(page.Text);
        }

        // nothing about prices yet: try the addresses where menus usually are
        if (texts.Count < MaxPages && texts.All(t => MenuText.FindBeerPrice(t) is null))
            foreach (var guess in MenuHtml.GuessedMenuPages(first, read).Take(MaxPages - read.Count))
            {
                var page = await GetPageAsync(guess, ct);
                if (page.Ok) { texts.Add(page.Text); if (MenuText.FindBeerPrice(page.Text) is not null) break; }
            }
        return new MenuFetch(true, texts);
    }

    private sealed record Page(string Raw, string Text, bool Ok);

    private async Task<Page> GetPageAsync(Uri url, CancellationToken ct)
    {
        var failed = new Page("", "", false);
        try
        {
            if (!await AllowedByRobotsAsync(url, ct)) return failed;
            await WaitTurnAsync(url.Host, ct);

            var client = httpFactory.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("text/html,application/pdf;q=0.9,text/plain;q=0.8");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return failed;

            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (type == "application/pdf" || MenuHtml.IsPdf(url))
            {
                var text = MenuPdf.Text(await ReadBytesLimitedAsync(response, MaxPdfBytes, ct));
                return text is null ? failed : new Page("", text, true);
            }
            if (type is not ("text/html" or "text/plain" or "application/xhtml+xml")) return failed;
            var html = await ReadLimitedAsync(response, ct);
            return new Page(html, MenuHtml.Text(html), true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException or UriFormatException)
        {
            if (ct.IsCancellationRequested) throw;
            return failed;
        }
    }

    private const int MaxPdfBytes = 3_000_000;

    private static async Task<byte[]> ReadBytesLimitedAsync(HttpResponseMessage response, int limit, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > limit) return [];   // too big to be a menu: left out
        }
        return buffer.ToArray();
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length >= MaxBytes) break;   // a long page is read as far as the limit
        }
        var encoding = System.Text.Encoding.UTF8;
        try { if (response.Content.Headers.ContentType?.CharSet is { } cs) encoding = System.Text.Encoding.GetEncoding(cs.Trim('"')); } catch (ArgumentException) { }
        return encoding.GetString(buffer.ToArray());
    }

    private async Task<bool> AllowedByRobotsAsync(Uri url, CancellationToken ct)
    {
        var key = "robots:" + url.GetLeftPart(UriPartial.Authority);
        if (!cache.TryGetValue(key, out string? robots))
        {
            robots = "";
            try
            {
                await WaitTurnAsync(url.Host, ct);
                using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url, "/robots.txt"));
                using var response = await httpFactory.CreateClient(ClientName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                if (response.IsSuccessStatusCode) robots = await ReadLimitedAsync(response, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                if (ct.IsCancellationRequested) throw;   // no robots.txt to be had: the site is treated as open
            }
            cache.Set(key, robots, TimeSpan.FromHours(12));
        }
        return MenuHtml.RobotsAllow(robots, Agent, url.PathAndQuery);
    }

    private async Task WaitTurnAsync(string host, CancellationToken ct)
    {
        SemaphoreSlim gate;
        lock (HostLocks) gate = HostLocks.TryGetValue(host, out var g) ? g : HostLocks[host] = new SemaphoreSlim(1, 1);
        await gate.WaitAsync(ct);
        try
        {
            var wait = TimeSpan.FromSeconds(options.Value.SecondsBetweenRequests);
            DateTime last;
            lock (LastRequest) last = LastRequest.GetValueOrDefault(host);
            var left = last + wait - DateTime.UtcNow;
            if (left > TimeSpan.Zero) await Task.Delay(left, ct);
            lock (LastRequest) LastRequest[host] = DateTime.UtcNow;
        }
        finally { gate.Release(); }
    }

    /// <summary>The web client: it will only connect to public addresses, so a website cannot send us to the machine or the network we run on.</summary>
    internal static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var allowed = addresses.Where(PublicAddress.IsPublic).ToArray();
            if (allowed.Length == 0) throw new HttpRequestException("Not a public address.");

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        },
    };
}

/// <summary>Tells public internet addresses from the ones that belong to a machine or a private network.</summary>
internal static class PublicAddress
{
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None)) return false;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 10
                || b[0] == 127
                || b[0] == 0
                || (b[0] == 100 && b[1] is >= 64 and <= 127)       // carrier-grade NAT
                || (b[0] == 169 && b[1] == 254)                    // link-local, which includes cloud metadata
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 198 && b[1] is 18 or 19)
                || b[0] >= 224);                                   // multicast and reserved
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal) return false;
        }
        return true;
    }
}
