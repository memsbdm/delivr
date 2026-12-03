using System.Text.Json;
using Delivr.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
  public void Configure(EntityTypeBuilder<Event> builder)
  {
    builder.HasKey(value => value.Id);
    builder.Property(value => value.ContentType).HasMaxLength(256).IsRequired();
    builder.Property(value => value.Body).IsRequired();
    builder.Property(value => value.IdempotencyKey).HasMaxLength(256);
    builder.Property(value => value.Headers).HasColumnType("jsonb")
        .HasConversion(value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
            value => JsonSerializer.Deserialize<Dictionary<string, string>>(value, (JsonSerializerOptions?)null)!)
        .Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
            (left, right) => left != null && right != null && left.OrderBy(pair => pair.Key).SequenceEqual(right.OrderBy(pair => pair.Key)),
            value => value.OrderBy(pair => pair.Key).Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
            value => new Dictionary<string, string>(value)));
    builder.HasIndex(value => new { value.SourceId, value.IdempotencyKey }).IsUnique();
    builder.HasIndex(value => new { value.ReceivedAt, value.Id });
    builder.HasOne(value => value.Source).WithMany().HasForeignKey(value => value.SourceId).OnDelete(DeleteBehavior.Restrict);
  }
}
