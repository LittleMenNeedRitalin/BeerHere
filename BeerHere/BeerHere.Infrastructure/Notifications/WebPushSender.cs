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

    /// <summary>VAPID keys. Leave empty to have them created and stored in <see cref="KeyStorePath"/>.</summary>
    public string? PublicKey { get; set; }
    public string? PrivateKey { get; set; }

    /// <summary>
    /// Folder where generated VAPID keys are kept (file vapid.json), so they survive restarts.
    /// Defaults to App_Data in Development; the Docker image sets /data (the persistent volume).
    /// If neither keys nor a folder are configured, web push is disabled.
    /// </summary>
    public string? KeyStorePath { get; set; }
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
            var folder = !string.IsNullOrWhiteSpace(o.KeyStorePath)
                ? o.KeyStorePath
                : env.IsDevelopment() ? Path.Combine(env.ContentRootPath, "App_Data") : null;

            (pub, priv) = folder is null ? (null, null) : LoadOrCreateKeys(folder, logger);
            if (pub is null)
                logger.LogWarning("No VAPID keys and no WebPush:KeyStorePath; web push is disabled.");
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

    private static (string? Public, string? Private) LoadOrCreateKeys(string folder, ILogger logger)
    {
        try
        {
            var path = Path.Combine(folder, "vapid.json");
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<Keys>(File.ReadAllText(path));
                if (saved is { Public: not null, Private: not null }) return (saved.Public, saved.Private);
            }

            var keys = VapidHelper.GenerateVapidKeys();
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(new Keys(keys.PublicKey, keys.PrivateKey)));
            logger.LogInformation("Created new VAPID keys in {Path}", path);
            return (keys.PublicKey, keys.PrivateKey);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogError(ex, "Could not read or write VAPID keys in {Folder}; web push is disabled", folder);
            return (null, null);
        }
    }

    private sealed record Keys(string? Public, string? Private);
}
