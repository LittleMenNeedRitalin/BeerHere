using BeerHere.Application.Notifications;
using BeerHere.Domain.Users;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace BeerHere.Services;

/// <summary>
/// Per-circuit link between the top bar (which knows whether the tab is in the foreground) and the
/// connection state. A disconnected circuit is kept for minutes so people can come back to where they were,
/// but while it is disconnected nobody is looking, so the user must not count as "viewing the app".
/// </summary>
public sealed class PresenceState
{
    public UserId? User { get; set; }
    public object? Viewer { get; set; }

    /// <summary>Raised when the connection comes back, so the tab can report its visibility again.</summary>
    public event Action? Reconnected;

    internal void RaiseReconnected() => Reconnected?.Invoke();
}

internal sealed class PresenceCircuitHandler(PresenceState presence, IRealtimeHub hub) : CircuitHandler
{
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken ct)
    {
        if (presence is { User: { } user, Viewer: { } viewer }) hub.SetVisible(user, viewer, false);
        return Task.CompletedTask;
    }

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken ct)
    {
        presence.RaiseReconnected();
        return Task.CompletedTask;
    }
}
