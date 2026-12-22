using BeerHere.Domain.Badges;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Items;
using BeerHere.Domain.Pool;
using BeerHere.Domain.Chat;
using BeerHere.Domain.Friendships;
using BeerHere.Domain.Notifications;
using BeerHere.Domain.Pings;
using BeerHere.Domain.Push;
using BeerHere.Domain.Safety;
using BeerHere.Domain.Social;
using BeerHere.Infrastructure.Bars.Cache;
using BeerHere.Domain.SharedKernel;
using BeerHere.Domain.Users;
using BeerHere.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BeerHere.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<UserAvatar> UserAvatars => Set<UserAvatar>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<User> DomainUsers => Set<User>();
    public DbSet<BarStamp> BarStamps => Set<BarStamp>();
    public DbSet<StampPhoto> StampPhotos => Set<StampPhoto>();
    public DbSet<StampReaction> StampReactions => Set<StampReaction>();
    public DbSet<PingArrival> PingArrivals => Set<PingArrival>();
    public DbSet<FriendGroup> FriendGroups => Set<FriendGroup>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChessGame> ChessGames => Set<ChessGame>();
    public DbSet<PoolGame> PoolGames => Set<PoolGame>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<ItemTrade> ItemTrades => Set<ItemTrade>();
    public DbSet<BeerHere.Domain.Stout.GSplit> GSplits => Set<BeerHere.Domain.Stout.GSplit>();
    public DbSet<BeerHere.Domain.Stout.StoutBar> StoutBars => Set<BeerHere.Domain.Stout.StoutBar>();
    public DbSet<BeerHere.Domain.Stout.BeerPriceReport> BeerPriceReports => Set<BeerHere.Domain.Stout.BeerPriceReport>();
    public DbSet<BeerHere.Domain.Fun.SecretPin> SecretPins => Set<BeerHere.Domain.Fun.SecretPin>();
    public DbSet<BeerHere.Domain.Lingo.LingoProgress> LingoProgress => Set<BeerHere.Domain.Lingo.LingoProgress>();
    public DbSet<BeerHere.Domain.Fun.SprayDuel> SprayDuels => Set<BeerHere.Domain.Fun.SprayDuel>();
    public DbSet<BeerHere.Domain.Cards.ChicagoTable> ChicagoTables => Set<BeerHere.Domain.Cards.ChicagoTable>();
    public DbSet<BeerHere.Domain.Hitster.HitsterTable> HitsterTables => Set<BeerHere.Domain.Hitster.HitsterTable>();
    public DbSet<BeerHere.Domain.Hitster.HitsterTrack> HitsterTracks => Set<BeerHere.Domain.Hitster.HitsterTrack>();
    public DbSet<BeerHere.Domain.Wordfeud.WordfeudMatch> WordfeudMatches => Set<BeerHere.Domain.Wordfeud.WordfeudMatch>();
    public DbSet<BeerHere.Domain.Trivia.TriviaTable> TriviaTables => Set<BeerHere.Domain.Trivia.TriviaTable>();
    public DbSet<BeerHere.Domain.Shorts.Short> Shorts => Set<BeerHere.Domain.Shorts.Short>();
    public DbSet<BeerHere.Domain.Bars.BarProfile> BarProfiles => Set<BeerHere.Domain.Bars.BarProfile>();
    public DbSet<BeerHere.Domain.Clips.Clip> Clips => Set<BeerHere.Domain.Clips.Clip>();
    public DbSet<BeerHere.Domain.Clips.ClipCheer> ClipCheers => Set<BeerHere.Domain.Clips.ClipCheer>();
    public DbSet<BeerHere.Domain.Clips.ClipReport> ClipReports => Set<BeerHere.Domain.Clips.ClipReport>();
    public DbSet<BeerHere.Domain.Shorts.ShortLike> ShortLikes => Set<BeerHere.Domain.Shorts.ShortLike>();
    public DbSet<BeerHere.Domain.Stout.MenuScan> MenuScans => Set<BeerHere.Domain.Stout.MenuScan>();
    public DbSet<BeerHere.Domain.Stout.WeeklyChallenge> WeeklyChallenges => Set<BeerHere.Domain.Stout.WeeklyChallenge>();
    public DbSet<BeerHere.Domain.Stout.SplitDuel> SplitDuels => Set<BeerHere.Domain.Stout.SplitDuel>();
    public DbSet<InviteRedemption> InviteRedemptions => Set<InviteRedemption>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Ping> Pings => Set<Ping>();
    public DbSet<CachedBar> CachedBars => Set<CachedBar>();
    public DbSet<CachedBarTile> CachedBarTiles => Set<CachedBarTile>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot order/compare DateTimeOffset; store as UTC ticks.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToTicksConverter>();
        configurationBuilder.Properties<UserId>().HaveConversion<UserIdConverter>();
        configurationBuilder.Properties<FriendshipId>().HaveConversion<FriendshipIdConverter>();
    }
}
