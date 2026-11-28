using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Delivr.Domain.Entities;

namespace Delivr.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
  public void Configure(EntityTypeBuilder<User> builder)
  {
    builder.HasKey(u => u.Id);
    builder.Property(u => u.CreatedAt).IsRequired();
    builder.Property(u => u.UpdatedAt).IsRequired();
    builder.OwnsOne(u => u.Email, email =>
    {
      email.Property(e => e.Value)
              .HasColumnName("Email")
              .IsRequired();

      email.HasIndex(e => e.Value)
              .IsUnique();
    });
    builder.Property(u => u.PasswordHash).IsRequired();
  }
}
