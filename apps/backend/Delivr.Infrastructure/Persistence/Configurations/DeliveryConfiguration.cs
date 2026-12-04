using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
  public void Configure(EntityTypeBuilder<Delivery> builder)
  {
    builder.HasKey(value => value.Id);
    builder.Property(value => value.Status).HasMaxLength(20).IsRequired();
    builder.HasIndex(value => new { value.EventId, value.DestinationId });
    builder.HasIndex(value => new { value.Status, value.NextAttemptAt });
    builder.HasIndex(value => new { value.Status, value.LeaseExpiresAt });
    builder.HasIndex(value => new { value.DestinationId, value.Status, value.LeaseExpiresAt });
    builder.HasOne(value => value.Event).WithMany(value => value.Deliveries).HasForeignKey(value => value.EventId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne(value => value.Destination).WithMany().HasForeignKey(value => value.DestinationId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<Delivery>().WithMany().HasForeignKey(value => value.ReplayedFromDeliveryId).OnDelete(DeleteBehavior.NoAction);
  }
}
