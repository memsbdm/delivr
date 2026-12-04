using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Delivr.Infrastructure.Persistence;

public sealed class DemoRateWindow
{
  public string Key { get; set; } = "";
  public DateTimeOffset ExpiresAt { get; set; }
  public int Count { get; set; }
}

public sealed class DemoRateWindowConfiguration : IEntityTypeConfiguration<DemoRateWindow>
{
  public void Configure(EntityTypeBuilder<DemoRateWindow> builder)
  {
    builder.ToTable("DemoRateWindows");
    builder.HasKey(value => value.Key);
    builder.Property(value => value.Key).HasMaxLength(160);
    builder.HasIndex(value => value.ExpiresAt);
  }
}
