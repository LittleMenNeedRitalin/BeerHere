namespace Lykke.Web;

/// <summary>The edits the admin has not saved yet, kept for a short while so they can be looked at on the real page (/lykke-live?preview=1) before they go live.</summary>
public sealed class PreviewDraft(TimeProvider time)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private readonly object gate = new();
    private LykkeLive? draft;
    private DateTimeOffset expires;

    public void Set(LykkeLive input)
    {
        lock (gate) { draft = LykkeStore.Clean(input); expires = time.GetUtcNow() + Lifetime; }
    }

    public LykkeLive? Get()
    {
        lock (gate) return draft is not null && time.GetUtcNow() < expires ? draft : null;
    }
}
