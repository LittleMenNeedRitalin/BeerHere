using BeerHere.Domain.Badges;
using BeerHere.Domain.Chat;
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
