using Delivr.Domain.Entities;
using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.Entities;

public sealed class SourceTests
{
  private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public void PlannedRotationAcceptsBothKeysOnlyDuringOverlap()
  {
    var oldKey = RoutingKey.Generate();
    var source = CreateSource(oldKey);
    var newKey = RoutingKey.Generate();
    source.Rotate(newKey, Now.AddHours(24));

    Assert.True(source.Accepts(oldKey, Now.AddHours(23)));
    Assert.True(source.Accepts(newKey, Now.AddHours(23)));
    Assert.False(source.Accepts(oldKey, Now.AddHours(24)));
    Assert.True(source.Accepts(newKey, Now.AddHours(24)));
  }

  [Fact]
  public void ImmediateRotationRevokesTheOldKey()
  {
    var oldKey = RoutingKey.Generate();
    var source = CreateSource(oldKey);
    var newKey = RoutingKey.Generate();

    source.Rotate(newKey, null);

    Assert.False(source.Accepts(oldKey, Now));
    Assert.True(source.Accepts(newKey, Now));
    Assert.Null(source.PreviousRoutingKey);
  }

  [Fact]
  public void DisabledAndArchivedSourcesAcceptNoKeys()
  {
    var key = RoutingKey.Generate();
    var disabled = CreateSource(key);
    disabled.SetEnabled(false);
    var archived = CreateSource(key);
    archived.Archive(Now);

    Assert.False(disabled.Accepts(key, Now));
    Assert.False(archived.Accepts(key, Now));
  }

  private static Source CreateSource(RoutingKey key) =>
      new(Guid.CreateVersion7(), Assert.IsType<SourceName>(SourceName.Create("GitHub").Value), key);
}
