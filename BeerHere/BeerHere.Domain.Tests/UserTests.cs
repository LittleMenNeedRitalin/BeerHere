using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;

namespace BeerHere.Domain.Tests;

public class UserTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);

    [Fact]
    public void Register_adult_succeeds_and_trims_name()
    {
        var user = User.Register(UserId.New(), "  Kalle  ", new DateOnly(2000, 1, 1), Today);
        Assert.Equal("Kalle", user.DisplayName);
        Assert.False(user.OpenToRandom);
    }

    [Fact]
    public void Register_underage_throws()
    {
        // Turns 18 tomorrow.
        var dob = new DateOnly(2008, 11, 28);
        Assert.Throws<DomainException>(() => User.Register(UserId.New(), "Kalle", dob, Today));
    }

    [Fact]
    public void Register_exactly_18_today_succeeds()
    {
        var dob = new DateOnly(2008, 11, 27);
        Assert.NotNull(User.Register(UserId.New(), "Kalle", dob, Today));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Register_blank_name_throws(string name) =>
        Assert.Throws<DomainException>(() => User.Register(UserId.New(), name, new DateOnly(2000, 1, 1), Today));

    [Fact]
    public void Register_too_long_name_throws() =>
        Assert.Throws<DomainException>(() =>
            User.Register(UserId.New(), new string('a', User.DisplayNameMaxLength + 1), new DateOnly(2000, 1, 1), Today));

    [Fact]
    public void UpdatePosition_stores_position_and_time()
    {
        var user = User.Register(UserId.New(), "Kalle", new DateOnly(2000, 1, 1), Today);
        var now = DateTimeOffset.UtcNow;
        user.UpdatePosition(new GeoPosition(59.33, 18.06), now);
        Assert.InRange(user.LastKnownPosition!.Latitude, 59.33 - User.PositionGridDegrees, 59.33 + User.PositionGridDegrees);
        Assert.Equal(now, user.PositionUpdatedAt);
    }
}
