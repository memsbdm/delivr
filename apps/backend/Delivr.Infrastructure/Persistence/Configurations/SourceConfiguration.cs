using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class SourceConfiguration : IEntityTypeConfiguration<Source>
{
  public void Configure(EntityTypeBuilder<Source> builder)
  {
    builder.HasKey(source => source.Id);
    builder.Property(source => source.CreatedAt).IsRequired();
    builder.Property(source => source.UpdatedAt).IsRequired();
    builder.Property(source => source.Name)
        .HasConversion(name => name.Value, value => SourceName.Create(value).AsT0)
        .HasMaxLength(SourceName.MaxLength)
        .IsRequired();
    builder.Property(source => source.RoutingKey)
        .HasConversion(key => key.Value, value => RoutingKey.Create(value).AsT0)
        .HasMaxLength(RoutingKey.Length)
        .IsRequired();
    builder.Property(source => source.PreviousRoutingKey)
        .HasConversion(key => key == null ? null : key.Value, value => value == null ? null : RoutingKey.Create(value).AsT0)
        .HasMaxLength(RoutingKey.Length);
    builder.Property(source => source.IsEnabled).IsRequired();
    builder.Ignore(source => source.IsArchived);
    builder.HasIndex(source => source.RoutingKey).IsUnique();
    builder.HasIndex(source => source.PreviousRoutingKey).IsUnique();
    builder.HasIndex(source => new { source.ProjectId, source.Id });
    builder.HasOne(source => source.Project)
        .WithMany()
        .HasForeignKey(source => source.ProjectId)
        .OnDelete(DeleteBehavior.Cascade);
  }
}
