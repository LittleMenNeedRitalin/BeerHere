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
    }
}
