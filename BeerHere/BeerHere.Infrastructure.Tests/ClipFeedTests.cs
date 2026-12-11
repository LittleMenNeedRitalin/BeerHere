using BeerHere.Application.Clips;
using BeerHere.Domain.Clips;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace BeerHere.Infrastructure.Tests;

internal sealed class FakeClipChecker : IClipChecker
{
    public Task<ClipCheck> CheckAsync(string provider, string externalId, CancellationToken ct = default) => Task.FromResult(externalId switch
    {
        "gone_______" => new ClipCheck(false, false, null),
        "blocked____" => new ClipCheck(true, false, null),
        _ => new ClipCheck(true, true, "Titel " + externalId),
    });
}

public sealed class ClipFeedTests : IAsyncLifetime
{
    private TestApp _app = null!;
    private UserId _abbe, _anna, _bosse;

    public async Task InitializeAsync()
    {
        _app = await TestApp.CreateAsync(s => s.AddScoped<IClipChecker, FakeClipChecker>());
        _abbe = await _app.AddUserAsync("Abbe");
        _anna = await _app.AddUserAsync("Anna");
        _bosse = await _app.AddUserAsync("Bosse");
        await _app.RunAsync(async sp =>
        {
            (await sp.GetRequiredService<IUserRepository>().GetAsync(_abbe))!.MakeSuperAdmin();
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
    }

    public Task DisposeAsync() => _app.DisposeAsync().AsTask();

    private Task<T> Feed<T>(Func<ClipFeedService, Task<T>> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ClipFeedService>()));
    private Task Feed(Func<ClipFeedService, Task> f) => _app.RunAsync(sp => f(sp.GetRequiredService<ClipFeedService>()));

    [Theory]
    [InlineData("https://www.youtube.com/shorts/abcdefghijk", "abcdefghijk")]
    [InlineData("https://youtube.com/watch?v=abcdefghijk&t=5s", "abcdefghijk")]
    [InlineData("https://www.youtube.com/watch?feature=share&v=abcdefghijk", "abcdefghijk")]
    [InlineData("https://youtu.be/abcdefghijk?si=xyz", "abcdefghijk")]
    [InlineData("https://www.youtube.com/embed/abcdefghijk", "abcdefghijk")]
    [InlineData("abcdefghijk", "abcdefghijk")]
    public void Links_to_a_film_give_its_id(string link, string id) => Assert.Equal(("youtube", id), ClipFeedService.Parse(link));

    [Theory]
    [InlineData("")]
    [InlineData("https://example.com/video/1")]
    [InlineData("https://www.youtube.com/channel/UC12345678901")]
    [InlineData("hej")]
    public void Other_links_are_not_films(string link) => Assert.Null(ClipFeedService.Parse(link));

    [Fact]
    public async Task The_owners_films_show_at_once_and_other_peoples_wait_until_they_are_approved()
    {
        await Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/aaaaaaaaaaa"));
        var waiting = await Feed(s => s.SuggestAsync(_anna, "https://youtu.be/bbbbbbbbbbb"));
        Assert.Equal(ClipStatus.Pending, waiting.Status);

        Assert.Equal("aaaaaaaaaaa", Assert.Single(await Feed(s => s.FeedAsync(_bosse, 0))).ExternalId);   // only the approved one
        Assert.Equal("bbbbbbbbbbb", Assert.Single(await Feed(s => s.WaitingAsync(_abbe))).ExternalId);
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.WaitingAsync(_anna)));                // only the owner sees what waits

        await Feed(s => s.ApproveAsync(_abbe, waiting.Id));
        Assert.Equal(2, (await Feed(s => s.FeedAsync(_bosse, 0))).Count);
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.ApproveAsync(_anna, waiting.Id)));
    }

    [Fact]
    public async Task A_film_that_does_not_exist_cannot_be_shown_elsewhere_or_is_already_there_is_refused()
    {
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/gone_______")));
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/blocked____")));
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.SuggestAsync(_abbe, "https://example.com/x")));

        await Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/aaaaaaaaaaa"));
        await Assert.ThrowsAsync<DomainException>(() => Feed(s => s.SuggestAsync(_anna, "https://www.youtube.com/shorts/aaaaaaaaaaa")));   // the same film in another link
    }

    [Fact]
    public async Task Cheers_are_given_and_taken_back_and_three_reports_hide_a_film_until_the_owner_decides()
    {
        var clip = await Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/aaaaaaaaaaa"));

        Assert.Equal((1, true), await Feed(s => s.ToggleCheerAsync(_anna, clip.Id)));
        Assert.Equal((2, true), await Feed(s => s.ToggleCheerAsync(_bosse, clip.Id)));
        Assert.True(Assert.Single(await Feed(s => s.FeedAsync(_anna, 0))).CheeredByMe);
        Assert.Equal((1, false), await Feed(s => s.ToggleCheerAsync(_anna, clip.Id)));

        await Feed(s => s.ReportAsync(_anna, clip.Id));
        await Feed(s => s.ReportAsync(_anna, clip.Id));   // the same person twice counts once
        await Feed(s => s.ReportAsync(_bosse, clip.Id));
        Assert.Single(await Feed(s => s.FeedAsync(_anna, 0)));
        await Feed(s => s.ReportAsync(_abbe, clip.Id));   // the third
        Assert.Empty(await Feed(s => s.FeedAsync(_anna, 0)));
        Assert.Equal(ClipStatus.Hidden, Assert.Single(await Feed(s => s.WaitingAsync(_abbe))).Status);

        await Feed(s => s.ApproveAsync(_abbe, clip.Id));  // the owner looked and put it back
        Assert.Single(await Feed(s => s.FeedAsync(_anna, 0)));
        await Feed(s => s.RemoveAsync(_abbe, clip.Id));
        Assert.Empty(await Feed(s => s.FeedAsync(_anna, 0)));
    }

    [Fact]
    public async Task The_feed_has_an_order_of_its_own_for_each_person_that_stays_the_same_and_comes_in_pages()
    {
        for (var i = 0; i < 9; i++) await Feed(s => s.SuggestAsync(_abbe, "https://youtu.be/vid0000000" + i));

        var first = await Feed(s => s.FeedAsync(_anna, 0));
        var second = await Feed(s => s.FeedAsync(_anna, 1));
        Assert.Equal(ClipFeedService.PageSize, first.Count);
        Assert.Equal(3, second.Count);
        Assert.Empty(first.Select(c => c.Id).Intersect(second.Select(c => c.Id)));
        Assert.Equal(first.Select(c => c.Id), (await Feed(s => s.FeedAsync(_anna, 0))).Select(c => c.Id));            // the same again
        Assert.NotEqual(first.Select(c => c.Id), (await Feed(s => s.FeedAsync(_bosse, 0))).Select(c => c.Id));        // another person, another order
    }
}
