using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
  public void Configure(EntityTypeBuilder<User> builder)
  {
    builder.HasKey(u => u.Id);
    builder.Property(u => u.CreatedAt).IsRequired();
    builder.Property(u => u.UpdatedAt).IsRequired();
    builder.HasOne(u => u.Organization)
        .WithOne()
        .HasForeignKey<User>(u => u.OrganizationId)
        .OnDelete(DeleteBehavior.Cascade);
    builder.HasIndex(u => u.OrganizationId).IsUnique();
    builder.OwnsOne(u => u.FullName, fullName =>
    {
      fullName.Property(name => name.Value)
          .HasColumnName("FullName")
          .HasMaxLength(100)
          .IsRequired();
    });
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
