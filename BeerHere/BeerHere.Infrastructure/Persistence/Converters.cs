using BeerHere.Domain.Friendships;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BeerHere.Infrastructure.Persistence;

public sealed class DateTimeOffsetToTicksConverter()
    : ValueConverter<DateTimeOffset, long>(d => d.UtcTicks, t => new DateTimeOffset(t, TimeSpan.Zero));

public sealed class UserIdConverter() : ValueConverter<UserId, Guid>(id => id.Value, v => new UserId(v));

public sealed class FriendshipIdConverter() : ValueConverter<FriendshipId, Guid>(id => id.Value, v => new FriendshipId(v));
