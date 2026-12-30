using BeerHere.Domain.Badges;
using BeerHere.Domain.Chat;
using BeerHere.Domain.Chess;
using BeerHere.Domain.Items;
using BeerHere.Domain.Pool;
using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(u => u.Id);
        b.Property(u => u.Id).ValueGeneratedNever();
        b.Property(u => u.DisplayName).HasMaxLength(User.DisplayNameMaxLength).IsRequired();
        b.Property(u => u.DateOfBirth).IsRequired();
        b.ComplexProperty(u => u.LastKnownPosition);
        b.Ignore(u => u.DomainEvents);
        b.HasIndex(u => u.DisplayName);
        b.Property(u => u.InviteCode).HasMaxLength(12);
        b.HasIndex(u => u.InviteCode).IsUnique();          // several users without a code (NULL) are fine
        b.Property(u => u.Status).HasConversion<string>().HasMaxLength(20).HasDefaultValue(UserStatus.None);
        b.Ignore(u => u.AvatarVersion);
        b.Property(u => u.IsSuperAdmin).HasDefaultValue(false);
        b.Property(u => u.InnerCircle).HasDefaultValue(false);
        b.Property(u => u.GothicFromStart).HasDefaultValue(false);
        b.Property(u => u.DachshundTheme).HasDefaultValue(false);
        b.Property(u => u.LingoAccess).HasDefaultValue(false);
        b.Property(u => u.Coins).HasDefaultValue(User.StartingCoins);
        b.Property(u => u.Showcase).HasMaxLength(200).HasDefaultValue("");
        b.Ignore(u => u.ShowcaseIds);
    }
}

internal sealed class InviteRedemptionConfiguration : IEntityTypeConfiguration<InviteRedemption>
{
    public void Configure(EntityTypeBuilder<InviteRedemption> b)
    {
        b.ToTable("InviteRedemptions");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Ignore(r => r.DomainEvents);
        b.HasIndex(r => r.InviteeId).IsUnique();   // a person can only be credited to one inviter
        b.HasIndex(r => r.InviterId);
    }
}

internal sealed class BarStampConfiguration : IEntityTypeConfiguration<BarStamp>
{
    public void Configure(EntityTypeBuilder<BarStamp> b)
    {
        b.ToTable("BarStamps");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.BarId).HasMaxLength(BarStamp.BarIdMaxLength).IsRequired();
        b.Property(s => s.BarName).HasMaxLength(BarStamp.BarNameMaxLength).IsRequired();
        b.Property(s => s.GroupSize).HasDefaultValue(1);
        b.Ignore(s => s.DomainEvents);
        b.HasIndex(s => new { s.UserId, s.BarId, s.Day }).IsUnique();   // one stamp per user, bar and day
    }
}

internal sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> b)
    {
        b.ToTable("ChatMessages");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Property(m => m.Text).HasMaxLength(ChatMessage.TextMaxLength).IsRequired();
        b.Ignore(m => m.IsRead);
        b.Ignore(m => m.DomainEvents);
        b.HasIndex(m => new { m.SenderId, m.RecipientId, m.SentAt });
        b.HasIndex(m => new { m.RecipientId, m.ReadAt });
    }
}

internal sealed class StampPhotoConfiguration : IEntityTypeConfiguration<StampPhoto>
{
    public void Configure(EntityTypeBuilder<StampPhoto> b)
    {
        b.ToTable("StampPhotos");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.ContentType).HasMaxLength(30).IsRequired();
        b.HasIndex(p => p.PingId);
        b.HasIndex(p => p.UserId);
    }
}

internal sealed class ChessGameConfiguration : IEntityTypeConfiguration<ChessGame>
{
    public void Configure(EntityTypeBuilder<ChessGame> b)
    {
        b.ToTable("ChessGames");
        b.HasKey(g => g.Id);
        b.Property(g => g.Id).ValueGeneratedNever();
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.Result).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.End).HasConversion<string>().HasMaxLength(24);
        b.Property(g => g.Fen).HasMaxLength(100).IsRequired();
        b.Property(g => g.Moves).HasMaxLength(8000).IsRequired();
        b.Ignore(g => g.DomainEvents);
        b.Ignore(g => g.TimeControl);
        b.Ignore(g => g.Position);
        b.Ignore(g => g.MoveList);
        b.Ignore(g => g.IsFinished);
        b.Ignore(g => g.IsOpen);
        b.Ignore(g => g.InviteeId);
        b.Ignore(g => g.InviteExpiresAt);
        b.Ignore(g => g.Turn);
        b.HasIndex(g => g.WhiteId);
        b.HasIndex(g => g.BlackId);
        b.HasIndex(g => g.Status);
    }
}

internal sealed class PoolGameConfiguration : IEntityTypeConfiguration<PoolGame>
{
    public void Configure(EntityTypeBuilder<PoolGame> b)
    {
        b.ToTable("PoolGames");
        b.HasKey(g => g.Id);
        b.Property(g => g.Id).ValueGeneratedNever();
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(g => g.End).HasConversion<string>().HasMaxLength(24);
        b.Property(g => g.Variant).HasConversion<string>().HasMaxLength(16);
        b.Property(g => g.PlayerOneGroup).HasConversion<string>().HasMaxLength(16);
        b.Property(g => g.BallInHand).HasConversion<string>().HasMaxLength(16);
        b.Property(g => g.Balls).HasMaxLength(600).IsRequired();
        b.Property(g => g.LastShotPotted).HasMaxLength(60).IsRequired();
        b.Property(g => g.LastShotFoul).HasMaxLength(120);
        b.Ignore(g => g.DomainEvents);
        b.Ignore(g => g.ShotClock);
        b.Ignore(g => g.IsFinished);
        b.Ignore(g => g.InviteeId);
        b.Ignore(g => g.CurrentBalls);
        b.Ignore(g => g.InviteExpiresAt);
        b.Ignore(g => g.TurnEndsAt);
        b.Ignore(g => g.VersusBot);
        b.Ignore(g => g.LastShotSeconds);
        b.HasIndex(g => g.PlayerOneId);
        b.HasIndex(g => g.PlayerTwoId);
        b.HasIndex(g => g.Status);
    }
}

internal sealed class InventoryItemConfiguration : IEntityTypeConfiguration<InventoryItem>
{
    public void Configure(EntityTypeBuilder<InventoryItem> b)
    {
        b.ToTable("InventoryItems");
        b.HasKey(i => i.Id);
        b.Property(i => i.Id).ValueGeneratedNever();
        b.Property(i => i.BarId).HasMaxLength(BarStamp.BarIdMaxLength).IsRequired();
        b.Property(i => i.BarName).HasMaxLength(BarStamp.BarNameMaxLength).IsRequired();
        b.Property(i => i.KindKey).HasMaxLength(30).IsRequired();
        b.Property(i => i.SkinId).HasMaxLength(80);
        b.Property(i => i.SkinName).HasMaxLength(160);
        b.Property(i => i.SkinImage).HasMaxLength(500);
        b.Property(i => i.SkinColor).HasMaxLength(12);
        b.Property(i => i.SkinCategory).HasMaxLength(40);
        b.Ignore(i => i.IsSkin);
        b.Ignore(i => i.PatternTier);
        b.Ignore(i => i.DomainEvents);
        b.Ignore(i => i.IsOpen);
        b.Ignore(i => i.IsLocked);
        b.Ignore(i => i.Wear);
        b.Ignore(i => i.Value);
        b.Ignore(i => i.Kind);
        b.Ignore(i => i.Name);
        b.HasIndex(i => i.OwnerId);
    }
}

internal sealed class ItemTradeConfiguration : IEntityTypeConfiguration<ItemTrade>
{
    public void Configure(EntityTypeBuilder<ItemTrade> b)
    {
        b.ToTable("ItemTrades");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(t => t.Offered).HasMaxLength(400).IsRequired();
        b.Property(t => t.Requested).HasMaxLength(400).IsRequired();
        b.Ignore(t => t.DomainEvents);
        b.Ignore(t => t.OfferedIds);
        b.Ignore(t => t.RequestedIds);
        b.Ignore(t => t.IsGift);
        b.HasIndex(t => t.FromId);
        b.HasIndex(t => t.ToId);
    }
}

internal sealed class GSplitConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.GSplit>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.GSplit> b)
    {
        b.ToTable("GSplits");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.BarId).HasMaxLength(100).IsRequired();
        b.Property(s => s.BarName).HasMaxLength(100).IsRequired();
        b.HasIndex(s => s.UserId);
        b.HasIndex(s => s.BarId);
    }
}

internal sealed class StoutBarConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.StoutBar>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.StoutBar> b)
    {
        b.ToTable("StoutBars");
        b.HasKey(s => s.BarId);
        b.Property(s => s.BarId).HasMaxLength(100).ValueGeneratedNever();
        b.Property(s => s.Name).HasMaxLength(100).IsRequired();
    }
}

internal sealed class SplitDuelConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.SplitDuel>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.SplitDuel> b)
    {
        b.ToTable("SplitDuels");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.Property(d => d.BarId).HasMaxLength(100).IsRequired();
        b.Property(d => d.BarName).HasMaxLength(100).IsRequired();
        b.Property(d => d.Code).HasMaxLength(64).IsRequired();
        b.HasIndex(d => d.Code).IsUnique();
        b.HasIndex(d => d.ChallengerId);
        b.HasIndex(d => d.OpponentId);
    }
}

internal sealed class MenuScanConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.MenuScan>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.MenuScan> b)
    {
        b.ToTable("MenuScans");
        b.HasKey(m => m.BarId);
        b.Property(m => m.BarId).HasMaxLength(100).ValueGeneratedNever();
        b.Property(m => m.Website).HasMaxLength(300).IsRequired();
        b.Property(m => m.Evidence).HasMaxLength(200);
    }
}

internal sealed class WeeklyChallengeConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.WeeklyChallenge>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.WeeklyChallenge> b)
    {
        b.ToTable("WeeklyChallenges");
        b.HasKey(c => c.WeekKey);
        b.Property(c => c.WeekKey).HasMaxLength(12).ValueGeneratedNever();
        b.Property(c => c.BarId).HasMaxLength(100).IsRequired();
        b.Property(c => c.BarName).HasMaxLength(100).IsRequired();
    }
}

internal sealed class BeerPriceReportConfiguration : IEntityTypeConfiguration<BeerHere.Domain.Stout.BeerPriceReport>
{
    public void Configure(EntityTypeBuilder<BeerHere.Domain.Stout.BeerPriceReport> b)
    {
        b.ToTable("BeerPriceReports");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.BarId).HasMaxLength(100).IsRequired();
        b.HasIndex(r => new { r.BarId, r.UserId }).IsUnique();
    }
}
