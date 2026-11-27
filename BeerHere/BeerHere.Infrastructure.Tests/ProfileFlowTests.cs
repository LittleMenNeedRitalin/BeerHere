using BeerHere.Application.Abstractions;
using BeerHere.Application.Friends;
using BeerHere.Application.Profile;
using BeerHere.Application.Safety;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using BeerHere.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BeerHere.Infrastructure.Tests;

public sealed class ProfileFlowTests : IAsyncLifetime
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<T> Use<TService, T>(Func<TService, Task<T>> action) where TService : notnull =>
        _app.RunAsync(sp => action(sp.GetRequiredService<TService>()));

    private Task Use<TService>(Func<TService, Task> action) where TService : notnull =>
        _app.RunAsync(sp => action(sp.GetRequiredService<TService>()));

    // ---- Invite links ----

    [Fact]
    public async Task Invite_code_is_stable_and_unique_per_user()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");

        var first = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));
        var second = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));
        var other = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(bosse));

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
    }

    [Fact]
    public async Task Using_an_invite_link_makes_you_friends_at_once_and_tells_the_inviter()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));

        var preview = await Use<FriendshipService, UserSummary?>(s => s.PreviewInviteAsync(code));
        Assert.Equal("Anna", preview!.DisplayName);

        var result = await Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, code));
        Assert.Equal(anna, result.Id);

        var overview = await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse));
        Assert.Equal("Anna", Assert.Single(overview.Friends).DisplayName);
        Assert.Empty(overview.Incoming); // no request to approve

        var forAnna = Assert.Single(await _app.InboxAsync(anna));
        Assert.Equal(NotificationKind.FriendAccepted, forAnna.Kind);
        Assert.Empty(await _app.InboxAsync(bosse)); // the person who joined is not told about their own click
    }

    [Fact]
    public async Task Invite_links_are_case_and_space_tolerant_but_reject_unknown_codes()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));

        await Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, $"  {code.ToUpperInvariant()} "));

        Assert.Null(await Use<FriendshipService, UserSummary?>(s => s.PreviewInviteAsync("zzzzzzzz")));
        Assert.Null(await Use<FriendshipService, UserSummary?>(s => s.PreviewInviteAsync("")));
        await Assert.ThrowsAsync<DomainException>(() => Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, "nonsense")));
    }

    [Fact]
    public async Task You_cannot_use_your_own_invite_link()
    {
        var anna = await _app.AddUserAsync("Anna");
        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));
        await Assert.ThrowsAsync<DomainException>(() => Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(anna, code)));
    }

    [Fact]
    public async Task A_blocked_person_cannot_use_the_link()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));
        await Use<SafetyService>(s => s.BlockAsync(anna, bosse));

        await Assert.ThrowsAsync<DomainException>(() => Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, code)));
        Assert.Empty((await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends);
    }

    [Fact]
    public async Task A_pending_request_is_accepted_by_the_invite_in_either_direction_and_twice_is_harmless()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(anna));

        await Use<FriendshipService>(s => s.SendRequestAsync(bosse, anna)); // Bosse had already asked Anna
        await Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, code));
        await Use<FriendshipService, UserSummary>(s => s.AcceptInviteAsync(bosse, code)); // opening the link again

        Assert.Equal("Anna", Assert.Single((await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends).DisplayName);
        Assert.Equal("Bosse", Assert.Single((await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(anna))).Friends).DisplayName);
    }

    // ---- Status ----

    [Fact]
    public async Task Thirsty_tells_friends_but_not_blocked_people_or_strangers_and_not_twice_in_a_row()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        var cilla = await _app.AddUserAsync("Cilla");
        var stranger = await _app.AddUserAsync("Stranger");
        await _app.BefriendAsync(anna, bosse);
        await _app.BefriendAsync(anna, cilla);
        await Use<SafetyService>(s => s.BlockAsync(cilla, anna));

        await Use<ProfileService>(s => s.SetStatusAsync(anna, UserStatus.Thirsty));

        Assert.Contains(await _app.InboxAsync(bosse), n => n.Kind == NotificationKind.FriendStatus && n.Title.Contains("Anna"));
        Assert.DoesNotContain(await _app.InboxAsync(cilla), n => n.Kind == NotificationKind.FriendStatus);
        Assert.Empty(await _app.InboxAsync(stranger));

        await Use<ProfileService>(s => s.SetStatusAsync(anna, UserStatus.None));
        await Use<ProfileService>(s => s.SetStatusAsync(anna, UserStatus.Thirsty));
        Assert.Single(await _app.InboxAsync(bosse), n => n.Kind == NotificationKind.FriendStatus);

        _app.Clock.Advance(User.ThirstyAnnounceCooldown + TimeSpan.FromMinutes(1));
        await Use<ProfileService>(s => s.SetStatusAsync(anna, UserStatus.Thirsty));
        Assert.Equal(2, (await _app.InboxAsync(bosse)).Count(n => n.Kind == NotificationKind.FriendStatus));
    }

    [Fact]
    public async Task Friends_see_the_status_until_it_expires()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        await Use<ProfileService>(s => s.SetStatusAsync(anna, UserStatus.Maybe));

        var seen = (await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends.Single();
        Assert.Equal(UserStatus.Maybe, seen.Status);

        _app.Clock.Advance(User.StatusLifetime + TimeSpan.FromMinutes(1));
        seen = (await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends.Single();
        Assert.Equal(UserStatus.None, seen.Status);
    }

    // ---- Name ----

    [Fact]
    public async Task Rename_is_saved_and_shown_to_friends_and_bad_names_are_rejected()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);

        await Use<ProfileService>(s => s.RenameAsync(anna, "  Anna Banan "));

        Assert.Equal("Anna Banan", (await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).DisplayName);
        Assert.Equal("Anna Banan", (await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends.Single().DisplayName);

        await Assert.ThrowsAsync<DomainException>(() => Use<ProfileService>(s => s.RenameAsync(anna, "   ")));
        await Assert.ThrowsAsync<DomainException>(() => Use<ProfileService>(s => s.RenameAsync(anna, new string('x', 51))));
    }

    // ---- Profile picture ----

    [Fact]
    public async Task Profile_picture_can_be_set_replaced_and_removed()
    {
        var anna = await _app.AddUserAsync("Anna");
        Assert.Null((await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).AvatarVersion);

        await Use<ProfileService>(s => s.SetAvatarAsync(anna, Jpeg));
        var first = (await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).AvatarVersion;
        Assert.NotNull(first);

        var stored = await Use<IAvatarRepository, UserAvatar?>(r => r.GetAsync(anna));
        Assert.Equal("image/jpeg", stored!.ContentType);
        Assert.Equal(Jpeg, stored.Data);

        _app.Clock.Advance(TimeSpan.FromMinutes(1));
        await Use<ProfileService>(s => s.SetAvatarAsync(anna, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9]));
        var second = (await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).AvatarVersion;
        Assert.NotEqual(first, second); // a new version, so browsers fetch the new picture
        Assert.Equal("image/png", (await Use<IAvatarRepository, UserAvatar?>(r => r.GetAsync(anna)))!.ContentType);

        await Use<ProfileService>(s => s.RemoveAvatarAsync(anna));
        Assert.Null((await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).AvatarVersion);
        Assert.Null(await Use<IAvatarRepository, UserAvatar?>(r => r.GetAsync(anna)));
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_rejected_and_nothing_is_stored()
    {
        var anna = await _app.AddUserAsync("Anna");
        await Assert.ThrowsAsync<DomainException>(() =>
            Use<ProfileService>(s => s.SetAvatarAsync(anna, "<svg onload=alert(1)>"u8.ToArray())));

        Assert.Null((await Use<ProfileService, ProfileView>(s => s.GetAsync(anna))).AvatarVersion);
        Assert.Null(await Use<IAvatarRepository, UserAvatar?>(r => r.GetAsync(anna)));
    }

    [Fact]
    public async Task Friends_get_the_picture_version_so_their_screens_show_it()
    {
        var anna = await _app.AddUserAsync("Anna");
        var bosse = await _app.AddUserAsync("Bosse");
        await _app.BefriendAsync(anna, bosse);
        await Use<ProfileService>(s => s.SetAvatarAsync(anna, Jpeg));

        var seen = (await Use<FriendshipService, FriendsOverview>(s => s.GetOverviewAsync(bosse))).Friends.Single();
        Assert.NotNull(seen.AvatarVersion);
    }

    // ---- Test notification ----

    [Fact]
    public async Task Test_notification_arrives_in_the_inbox_and_as_web_push()
    {
        var anna = await _app.AddUserAsync("Anna");
        await Use<ProfileService>(s => s.SavePushSubscriptionAsync(anna, "https://push.example/anna", "key", "auth"));

        await Use<ProfileService>(s => s.SendTestNotificationAsync(anna));

        var note = Assert.Single(await _app.InboxAsync(anna));
        Assert.Equal(NotificationKind.System, note.Kind);
        Assert.Single(_app.Push.Sent);
    }

    // ---- Sign-up through Google (or another provider) ----

    [Fact]
    public async Task External_sign_up_creates_a_verified_account_without_password_linked_to_the_provider()
    {
        var result = await Use<IAccountService, RegisterAccountResult>(s => s.RegisterExternalAsync(
            new RegisterExternalCommand("maja@example.com", "Maja", new DateOnly(1995, 5, 5), "Google", "google-subject-123")));

        Assert.True(result.Succeeded);
        var id = result.UserId!.Value;

        await _app.RunAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var identity = await users.FindByIdAsync(id.Value.ToString());
            Assert.True(identity!.EmailConfirmed);                       // Google has verified the address
            Assert.False(await users.HasPasswordAsync(identity));
            Assert.NotNull(await users.FindByLoginAsync("Google", "google-subject-123"));
        });

        var profile = await Use<ProfileService, ProfileView>(s => s.GetAsync(id));
        Assert.Equal("Maja", profile.DisplayName);
    }

    [Fact]
    public async Task External_sign_up_enforces_the_age_limit_and_leaves_nothing_behind()
    {
        var underage = DateOnly.FromDateTime(TestApp.Start.UtcDateTime).AddYears(-17);
        var result = await Use<IAccountService, RegisterAccountResult>(s => s.RegisterExternalAsync(
            new RegisterExternalCommand("barn@example.com", "Barn", underage, "Google", "google-subject-kid")));

        Assert.False(result.Succeeded);
        await _app.RunAsync(async sp =>
        {
            Assert.Null(await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync("barn@example.com"));
            Assert.Null(await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByLoginAsync("Google", "google-subject-kid"));
        });
    }

    [Fact]
    public async Task External_sign_up_never_takes_over_an_existing_account_with_the_same_email()
    {
        await Use<IAccountService, RegisterAccountResult>(s => s.RegisterAsync(
            new RegisterAccountCommand("same@example.com", "Hemligt123", "Original", new DateOnly(1990, 1, 1))));

        var result = await Use<IAccountService, RegisterAccountResult>(s => s.RegisterExternalAsync(
            new RegisterExternalCommand("same@example.com", "Imitator", new DateOnly(1990, 1, 1), "Google", "google-subject-x")));

        Assert.False(result.Succeeded);
        await _app.RunAsync(async sp =>
            Assert.Null(await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByLoginAsync("Google", "google-subject-x")));
    }

    // ---- Existing users (created before invite links existed) ----

    [Fact]
    public async Task Users_without_an_invite_code_get_one_the_first_time_they_need_it()
    {
        var id = UserId.New();
        await _app.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<AppDbContext>();
            db.DomainUsers.Add(User.Register(id, "Gammal", new DateOnly(1980, 1, 1), new DateOnly(2026, 11, 28)));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("UPDATE Users SET InviteCode = NULL");   // as if created before the feature existed
        });

        var code = await Use<ProfileService, string>(s => s.GetInviteCodeAsync(id));

        Assert.Equal(User.InviteCodeLength, code.Length);
        Assert.Equal(code, await Use<ProfileService, string>(s => s.GetInviteCodeAsync(id)));
    }
}
