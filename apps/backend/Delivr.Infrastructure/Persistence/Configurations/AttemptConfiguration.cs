using System.Text.Json;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class AttemptConfiguration : IEntityTypeConfiguration<Attempt>
{
  public void Configure(EntityTypeBuilder<Attempt> builder)
  {
    builder.HasKey(value => value.Id);
    builder.HasIndex(value => new { value.DeliveryId, value.Number }).IsUnique();
    builder.Property(value => value.Outcome).HasMaxLength(32).IsRequired();
    builder.Property(value => value.Error).HasMaxLength(32);
    builder.Property(value => value.ResponseHeaders).HasColumnType("jsonb")
        .HasConversion(value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
            value => JsonSerializer.Deserialize<Dictionary<string, string>>(value, (JsonSerializerOptions?)null)!)
        .Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
            (left, right) => left != null && right != null && left.OrderBy(pair => pair.Key).SequenceEqual(right.OrderBy(pair => pair.Key)),
            value => value.OrderBy(pair => pair.Key).Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
            value => new Dictionary<string, string>(value)));
    builder.Property(value => value.ResponseExcerpt).IsRequired();
    builder.HasOne<Delivery>().WithMany(value => value.Attempts).HasForeignKey(value => value.DeliveryId)
        .OnDelete(DeleteBehavior.Cascade);
  }
}
