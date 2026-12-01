using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class RouteConfiguration : IEntityTypeConfiguration<Route>
{
  public void Configure(EntityTypeBuilder<Route> builder)
  {
    builder.HasKey(route => route.Id);
    builder.Property(route => route.CreatedAt).IsRequired();
    builder.Property(route => route.UpdatedAt).IsRequired();
    builder.HasIndex(route => new { route.ProjectId, route.SourceId, route.DestinationId }).IsUnique();
    builder.HasOne(route => route.Project).WithMany().HasForeignKey(route => route.ProjectId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne(route => route.Source).WithMany().HasForeignKey(route => new { route.ProjectId, route.SourceId })
        .HasPrincipalKey(source => new { source.ProjectId, source.Id }).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne(route => route.Destination).WithMany().HasForeignKey(route => new { route.ProjectId, route.DestinationId })
        .HasPrincipalKey(destination => new { destination.ProjectId, destination.Id }).OnDelete(DeleteBehavior.Cascade);
  }
}
