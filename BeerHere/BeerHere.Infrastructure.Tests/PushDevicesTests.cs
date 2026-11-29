using BeerHere.Application.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure.Tests;

public class PushDevicesTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Extra_devices_can_be_removed_and_each_registered_device_gets_the_notification()
    {
        var anna = await _app.AddUserAsync("Anna");
        await _app.RunAsync(async sp =>
        {
            var profile = sp.GetRequiredService<ProfileService>();
            await profile.SavePushSubscriptionAsync(anna, "https://push.example/phone", "k1", "a1");
            await profile.SavePushSubscriptionAsync(anna, "https://push.example/old-browser", "k2", "a2");
        });
        Assert.Equal(2, await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().CountPushDevicesAsync(anna)));

        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().SendTestNotificationAsync(anna));
        Assert.Equal(2, _app.Push.Sent.Count);               // one per registered device

        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().RemoveOtherPushDevicesAsync(anna, "https://push.example/phone"));
        Assert.Equal(1, await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().CountPushDevicesAsync(anna)));

        _app.Push.Sent.Clear();
        await _app.RunAsync(sp => sp.GetRequiredService<ProfileService>().SendTestNotificationAsync(anna));
        var only = Assert.Single(_app.Push.Sent);
        Assert.Equal("https://push.example/phone", only.Target.Endpoint);
    }
}
