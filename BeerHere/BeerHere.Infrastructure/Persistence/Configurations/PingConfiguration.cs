using BeerHere.Domain.Pings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class PingConfiguration : IEntityTypeConfiguration<Ping>
{
    public void Configure(EntityTypeBuilder<Ping> b)
    {
        b.ToTable("Pings");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever().HasConversion(id => id.Value, v => new PingId(v));
        b.Property(p => p.Message).HasMaxLength(Ping.MessageMaxLength);
        b.Property(p => p.Audience).HasConversion<string>().HasMaxLength(30);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

        b.ComplexProperty(p => p.Venue, v =>
        {
            v.Property(x => x.Name).HasMaxLength(Venue.NameMaxLength).IsRequired();
            v.Property(x => x.Address).HasMaxLength(Venue.AddressMaxLength);
            v.Property(x => x.ExternalId).HasMaxLength(Venue.ExternalIdMaxLength);
            v.ComplexProperty(x => x.Position);
        });

        b.HasMany(p => p.Responses).WithOne().HasForeignKey("PingId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Responses).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasMany(p => p.Recipients).WithOne().HasForeignKey("PingId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Recipients).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.HasMany(p => p.Guests).WithOne().HasForeignKey("PingId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.Guests).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.Ignore(p => p.DomainEvents);
        b.Ignore(p => p.SentToFriends);
        b.Ignore(p => p.SentToRandom);
        b.HasIndex(p => p.CreatorId);
        b.HasIndex(p => p.StartsAt);
    }
}

internal sealed class PingResponseConfiguration : IEntityTypeConfiguration<PingResponse>
{
    public void Configure(EntityTypeBuilder<PingResponse> b)
    {
        b.ToTable("PingResponses");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.Property(r => r.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(r => r.Comment).HasMaxLength(PingResponse.CommentMaxLength);
        b.HasIndex("PingId", nameof(PingResponse.UserId)).IsUnique();
    }
}

internal sealed class PingRecipientConfiguration : IEntityTypeConfiguration<PingRecipient>
{
    public void Configure(EntityTypeBuilder<PingRecipient> b)
    {
        b.ToTable("PingRecipients");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).ValueGeneratedNever();
        b.HasIndex("PingId", nameof(PingRecipient.UserId)).IsUnique();
    }
}

internal sealed class PingGuestConfiguration : IEntityTypeConfiguration<PingGuest>
{
    public void Configure(EntityTypeBuilder<PingGuest> b)
    {
        b.ToTable("PingGuests");
        b.HasKey(g => g.Id);
        b.Property(g => g.Id).ValueGeneratedNever();
        b.HasIndex("PingId", nameof(PingGuest.UserId)).IsUnique();
        b.HasIndex(g => g.UserId);
    }
}
