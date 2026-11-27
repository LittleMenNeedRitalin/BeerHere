using System.Net;
using System.Text.Json;
using BeerHere.Application.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebPush;

namespace BeerHere.Infrastructure.Notifications;

public sealed class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>Contact for push services, as "mailto:..." or an https URL. Set this to a real address in production.</summary>
    public string Subject { get; set; } = "mailto:admin@example.com";

    /// <summary>VAPID keys. In Development they are generated into App_Data/vapid.json when missing; elsewhere they must be configured.</summary>
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }
}

internal sealed class WebPushSender : IPushSender
{
    private static readonly WebPushClient Client = new();

    private readonly VapidDetails? _vapid;
    private readonly ILogger<WebPushSender> _logger;

    public WebPushSender(IOptions<WebPushOptions> options, IHostEnvironment env, ILogger<WebPushSender> logger)
    {
        _logger = logger;
        var o = options.Value;
        string? pub = o.PublicKey, priv = o.PrivateKey;

        if (string.IsNullOrWhiteSpace(pub) || string.IsNullOrWhiteSpace(priv))
        {
            (pub, priv) = env.IsDevelopment() ? LoadOrCreateDevKeys(env.ContentRootPath) : (null, null);
            if (pub is null)
                logger.LogWarning("WebPush:PublicKey/PrivateKey are not configured; web push is disabled.");
        }

        if (pub is not null && priv is not null)
            _vapid = new VapidDetails(o.Subject, pub, priv);
    }

    public string? PublicKey => _vapid?.PublicKey;

    public async Task<PushResult> SendAsync(PushTarget target, PushPayload payload, CancellationToken ct = default)
    {
        if (_vapid is null) return PushResult.Failed;
        try
        {
            var subscription = new WebPush.PushSubscription(target.Endpoint, target.P256dh, target.Auth);
            var json = JsonSerializer.Serialize(new { title = payload.Title, body = payload.Body, url = payload.Url });
            await Client.SendNotificationAsync(subscription, json, _vapid, ct);
            return PushResult.Delivered;
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            return PushResult.Gone; // the user unsubscribed or the browser profile is gone
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Web push failed");
            return PushResult.Failed;
        }
    }

    private static (string? Public, string? Private) LoadOrCreateDevKeys(string contentRoot)
    {
        var path = Path.Combine(contentRoot, "App_Data", "vapid.json");
        if (File.Exists(path))
        {
            var saved = JsonSerializer.Deserialize<Keys>(File.ReadAllText(path));
            if (saved is { Public: not null, Private: not null }) return (saved.Public, saved.Private);
        }

        var keys = VapidHelper.GenerateVapidKeys();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new Keys(keys.PublicKey, keys.PrivateKey)));
        return (keys.PublicKey, keys.PrivateKey);
    }

    private sealed record Keys(string? Public, string? Private);
}
