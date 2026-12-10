using BeerHere.Domain.Cards;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class ChicagoTableConfiguration : IEntityTypeConfiguration<ChicagoTable>
{
    public void Configure(EntityTypeBuilder<ChicagoTable> b)
    {
        b.ToTable("ChicagoTables");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.InvitedIds).HasMaxLength(400).IsRequired();
        b.Property(t => t.JoinedIds).HasMaxLength(400).IsRequired();
        b.Ignore(t => t.Invited);
        b.Ignore(t => t.Joined);
        b.HasIndex(t => t.HostId);
    }
}
