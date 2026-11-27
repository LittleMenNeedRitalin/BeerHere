using BeerHere.Domain.Friendships;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Tests;

public class UserAvatarTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];
    private static readonly byte[] WebP = "RIFF\0\0\0\0WEBPVP8 "u8.ToArray();

    [Fact]
    public void Accepts_jpeg_png_and_webp_and_decides_the_type_from_the_bytes()
    {
        var id = UserId.New();
        Assert.Equal("image/jpeg", UserAvatar.Create(id, Jpeg, Now).ContentType);
        Assert.Equal("image/png", UserAvatar.Create(id, Png, Now).ContentType);
        Assert.Equal("image/webp", UserAvatar.Create(id, WebP, Now).ContentType);
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>")]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("GIF89a......")]
    [InlineData("just some text")]
    public void Rejects_everything_that_is_not_a_supported_image(string content) =>
        Assert.Throws<DomainException>(() => UserAvatar.Create(UserId.New(), System.Text.Encoding.UTF8.GetBytes(content), Now));

    [Fact]
    public void Rejects_empty_and_oversized_files()
    {
        Assert.Throws<DomainException>(() => UserAvatar.Create(UserId.New(), [], Now));
        var tooBig = new byte[UserAvatar.MaxBytes + 1];
        Jpeg.CopyTo(tooBig, 0);
        Assert.Throws<DomainException>(() => UserAvatar.Create(UserId.New(), tooBig, Now));
    }

    [Fact]
    public void Replace_swaps_the_image_and_keeps_the_owner()
    {
        var id = UserId.New();
        var avatar = UserAvatar.Create(id, Jpeg, Now);
        avatar.Replace(Png, Now.AddMinutes(5));
        Assert.Equal("image/png", avatar.ContentType);
        Assert.Equal(id, avatar.UserId);
        Assert.Equal(Now.AddMinutes(5), avatar.UpdatedAt);
    }

    [Fact]
    public void Replace_with_a_bad_file_leaves_the_old_image_untouched()
    {
        var avatar = UserAvatar.Create(UserId.New(), Jpeg, Now);
        Assert.Throws<DomainException>(() => avatar.Replace("not an image"u8.ToArray(), Now));
        Assert.Equal("image/jpeg", avatar.ContentType);
    }
}

public class UserProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static User NewUser() =>
        User.Register(UserId.New(), "Kalle", new DateOnly(1990, 1, 1), new DateOnly(2026, 11, 28));

    [Fact]
    public void New_users_get_an_invite_code_without_confusing_characters()
    {
        var code = NewUser().InviteCode;
        Assert.NotNull(code);
        Assert.Equal(User.InviteCodeLength, code!.Length);
        Assert.DoesNotContain(code, c => "0o1liO".Contains(c));
    }

    [Fact]
    public void Invite_codes_are_random()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => User.GenerateInviteCode()).ToHashSet();
        Assert.Equal(200, codes.Count);
    }

    [Fact]
    public void EnsureInviteCode_keeps_an_existing_code()
    {
        var user = NewUser();
        var first = user.InviteCode;
        Assert.Equal(first, user.EnsureInviteCode());
        Assert.Equal(first, user.InviteCode);
    }

    [Fact]
    public void Status_is_active_for_six_hours_then_gone()
    {
        var user = NewUser();
        user.SetStatus(UserStatus.Thirsty, Now);
        Assert.Equal(UserStatus.Thirsty, user.ActiveStatus(Now.AddHours(5)));
        Assert.Equal(UserStatus.None, user.ActiveStatus(Now + User.StatusLifetime));
    }

    [Fact]
    public void Clearing_the_status_removes_it_at_once()
    {
        var user = NewUser();
        user.SetStatus(UserStatus.Maybe, Now);
        user.SetStatus(UserStatus.None, Now.AddMinutes(1));
        Assert.Equal(UserStatus.None, user.ActiveStatus(Now.AddMinutes(1)));
    }

    [Fact]
    public void Only_thirsty_is_announced_and_not_more_than_once_per_cooldown()
    {
        var user = NewUser();
        Assert.False(user.SetStatus(UserStatus.Maybe, Now));                       // not thirsty: nothing to announce
        Assert.True(user.SetStatus(UserStatus.Thirsty, Now));                      // first time
        Assert.False(user.SetStatus(UserStatus.None, Now.AddMinutes(10)));
        Assert.False(user.SetStatus(UserStatus.Thirsty, Now.AddMinutes(20)));      // toggling again does not spam friends
        Assert.True(user.SetStatus(UserStatus.Thirsty, Now + User.ThirstyAnnounceCooldown));
    }

    [Fact]
    public void Avatar_version_follows_the_last_change()
    {
        var user = NewUser();
        Assert.Null(user.AvatarVersion);
        user.MarkAvatarChanged(Now);
        Assert.Equal(Now.UtcTicks, user.AvatarVersion);
        user.ClearAvatar();
        Assert.Null(user.AvatarVersion);
    }

    [Fact]
    public void Rename_validates_and_trims()
    {
        var user = NewUser();
        user.Rename("  Kalle Anka ");
        Assert.Equal("Kalle Anka", user.DisplayName);
        Assert.Throws<DomainException>(() => user.Rename("  "));
        Assert.Throws<DomainException>(() => user.Rename(new string('x', User.DisplayNameMaxLength + 1)));
    }
}

public class InviteFriendshipTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateAccepted_is_accepted_at_once_and_only_tells_the_inviter()
    {
        var inviter = UserId.New();
        var invitee = UserId.New();
        var f = Friendship.CreateAccepted(inviter, invitee, Now);

        Assert.Equal(FriendshipStatus.Accepted, f.Status);
        var accepted = Assert.Single(f.DomainEvents);
        Assert.IsType<FriendRequestAccepted>(accepted);
    }

    [Fact]
    public void Cannot_invite_yourself()
    {
        var me = UserId.New();
        Assert.Throws<DomainException>(() => Friendship.CreateAccepted(me, me, Now));
    }

    [Fact]
    public void AcceptViaInvite_turns_a_pending_request_into_a_friendship_in_either_direction()
    {
        var a = UserId.New();
        var b = UserId.New();
        var f = Friendship.Request(a, b, Now);
        f.AcceptViaInvite(Now);
        Assert.Equal(FriendshipStatus.Accepted, f.Status);
        Assert.Throws<DomainException>(() => f.AcceptViaInvite(Now)); // only once
    }
}
