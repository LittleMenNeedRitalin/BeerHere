using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Push;

/// <summary>A browser's web-push endpoint for one user. A user can have several (phone, laptop).</summary>
public sealed class PushSubscription : AggregateRoot<Guid>
{
    private PushSubscription() { }

    private PushSubscription(UserId user, string endpoint, string p256dh, string auth, DateTimeOffset now) : base(Guid.NewGuid())
    {
        UserId = user;
        Endpoint = endpoint;
        P256dh = p256dh;
        Auth = auth;
        CreatedAt = now;
    }

    public UserId UserId { get; private set; }
    public string Endpoint { get; private set; } = "";
    public string P256dh { get; private set; } = "";
    public string Auth { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }

    public static PushSubscription Create(UserId user, string endpoint, string p256dh, string auth, DateTimeOffset now)
    {
        if (endpoint is null || endpoint.Length > 500
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new DomainException("Notisadressen blev inte rätt. Testa slå på notiser igen.");
        if (string.IsNullOrWhiteSpace(p256dh) || string.IsNullOrWhiteSpace(auth))
            throw new DomainException("Notisnycklarna blev inte rätt. Testa slå på notiser igen.");
        return new PushSubscription(user, endpoint, p256dh, auth, now);
    }

    /// <summary>The same browser endpoint now belongs to (is signed in as) a different user.</summary>
    public void ReassignTo(UserId user, string p256dh, string auth)
    {
        UserId = user;
        P256dh = p256dh;
        Auth = auth;
    }
}
