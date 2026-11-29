using BeerHere.Application.Chat;
using BeerHere.Application.Safety;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure.Tests;

public class ChatFlowTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task Send(Domain.Users.UserId from, Domain.Users.UserId to, string text) =>
        _app.RunAsync(sp => sp.GetRequiredService<ChatService>().SendAsync(from, to, text));

    [Fact]
    public async Task Friends_can_chat_and_opening_the_thread_marks_messages_read()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);

        await Send(anna, bosse, "Öl ikväll?");

        var summary = (await _app.RunAsync(sp => sp.GetRequiredService<ChatService>().ListConversationsAsync(bosse))).Single();
        Assert.Equal(1, summary.Unread);
        Assert.Equal("Öl ikväll?", summary.LastText);
        Assert.Contains(await _app.InboxAsync(bosse), n => n.Kind == NotificationKind.Chat && n.Body == "Öl ikväll?");
        var unreadBefore = await _app.RunAsync(sp => sp.GetRequiredService<Application.Notifications.NotificationService>().CountUnreadAsync(bosse));

        var thread = await _app.RunAsync(sp => sp.GetRequiredService<ChatService>().OpenAsync(bosse, anna));
        Assert.Single(thread);
        Assert.False(thread[0].Mine);

        var after = (await _app.RunAsync(sp => sp.GetRequiredService<ChatService>().ListConversationsAsync(bosse))).Single();
        Assert.Equal(0, after.Unread);
        Assert.Equal(unreadBefore - 1, await _app.RunAsync(sp => sp.GetRequiredService<Application.Notifications.NotificationService>().CountUnreadAsync(bosse)));   // only the chat notification is cleared
    }

    [Fact]
    public async Task Strangers_cannot_chat()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        await Assert.ThrowsAsync<DomainException>(() => Send(anna, bosse, "Hej"));
    }

    [Fact]
    public async Task Blocked_friends_cannot_chat_and_empty_messages_are_rejected()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);

        await Assert.ThrowsAsync<DomainException>(() => Send(anna, bosse, "   "));

        await _app.RunAsync(sp => sp.GetRequiredService<SafetyService>().BlockAsync(bosse, anna));
        await Assert.ThrowsAsync<DomainException>(() => Send(anna, bosse, "Hej"));
    }

    [Fact]
    public async Task Flooding_is_limited()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);

        for (var i = 0; i < ChatService.MaxMessagesPerMinute; i++) await Send(anna, bosse, $"m{i}");

        await Assert.ThrowsAsync<DomainException>(() => Send(anna, bosse, "för mycket"));
    }
}
