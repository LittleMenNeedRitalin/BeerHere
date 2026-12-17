using BeerHere.Domain.Trivia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class TriviaTableConfiguration : IEntityTypeConfiguration<TriviaTable>
{
    public void Configure(EntityTypeBuilder<TriviaTable> b)
    {
        b.ToTable("TriviaTables");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.InvitedIds).HasMaxLength(400).IsRequired();
        b.Property(t => t.JoinedIds).HasMaxLength(400).IsRequired();
        b.Ignore(t => t.Invited);
        b.Ignore(t => t.Joined);
        b.HasIndex(t => t.HostId);
    }
}
