using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class DemoSessionConfiguration : IEntityTypeConfiguration<DemoSession>
{
  public void Configure(EntityTypeBuilder<DemoSession> builder)
  {
    builder.HasKey(value => value.Id);
    builder.HasIndex(value => value.OrganizationId).IsUnique();
    builder.HasIndex(value => value.ExpiresAt);
    builder.HasOne(value => value.Organization).WithMany().HasForeignKey(value => value.OrganizationId).OnDelete(DeleteBehavior.Cascade);
  }
}
