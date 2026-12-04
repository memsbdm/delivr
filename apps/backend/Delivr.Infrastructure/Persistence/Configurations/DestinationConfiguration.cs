using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence.Configurations;

public sealed class DestinationConfiguration : IEntityTypeConfiguration<Destination>
{
  public void Configure(EntityTypeBuilder<Destination> builder)
  {
    builder.HasKey(destination => destination.Id);
    builder.Property(destination => destination.CreatedAt).IsRequired();
    builder.Property(destination => destination.UpdatedAt).IsRequired();
    builder.Property(destination => destination.Name)
        .HasConversion(name => name.Value, value => DestinationName.Create(value).AsT0)
        .HasMaxLength(DestinationName.MaxLength)
        .IsRequired();
    builder.Property(destination => destination.Url)
        .HasConversion(url => url.Value, value => DestinationUrl.Restore(value))
        .HasMaxLength(DestinationUrl.MaxLength)
        .IsRequired();
    builder.Property(destination => destination.EncryptedSigningSecret).IsRequired();
    builder.Property(destination => destination.EncryptionKeyVersion).HasMaxLength(100).IsRequired();
    builder.Property(destination => destination.PreviousEncryptionKeyVersion).HasMaxLength(100);
    builder.Property(destination => destination.IsEnabled).IsRequired();
    builder.Property(destination => destination.SimulatorMode).HasMaxLength(20);
    builder.Ignore(destination => destination.IsArchived);
    builder.HasIndex(destination => new { destination.ProjectId, destination.Id });
    builder.HasOne(destination => destination.Project)
        .WithMany()
        .HasForeignKey(destination => destination.ProjectId)
        .OnDelete(DeleteBehavior.Cascade);
  }
}
