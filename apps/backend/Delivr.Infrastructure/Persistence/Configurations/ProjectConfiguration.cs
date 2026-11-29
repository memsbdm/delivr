using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
  public void Configure(EntityTypeBuilder<Project> builder)
  {
    builder.HasKey(project => project.Id);
    builder.Property(project => project.CreatedAt).IsRequired();
    builder.Property(project => project.UpdatedAt).IsRequired();
    builder.Property(project => project.ArchivedAt);
    builder.Ignore(project => project.IsArchived);
    builder.Property(project => project.Name)
        .HasConversion(name => name.Value, value => ProjectName.Create(value).AsT0)
        .HasMaxLength(ProjectName.MaxLength)
        .IsRequired();
    builder.Property<string>("NormalizedName")
        .HasMaxLength(ProjectName.MaxLength)
        .IsRequired();
    builder.HasIndex(project => new { project.OrganizationId, project.Id });
    builder.HasIndex("OrganizationId", "NormalizedName")
        .IsUnique()
        .HasFilter("\"ArchivedAt\" IS NULL");
    builder.HasOne(project => project.Organization)
        .WithMany()
        .HasForeignKey(project => project.OrganizationId)
        .OnDelete(DeleteBehavior.Cascade);
  }
}
