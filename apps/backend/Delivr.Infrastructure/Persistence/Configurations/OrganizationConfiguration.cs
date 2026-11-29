using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
  public void Configure(EntityTypeBuilder<Organization> builder)
  {
    builder.HasKey(organization => organization.Id);
    builder.Property(organization => organization.CreatedAt).IsRequired();
    builder.Property(organization => organization.UpdatedAt).IsRequired();
  }
}
