using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.ValueObjects;

public sealed class FullNameTests
{
  [Fact]
  public void CreateTrimsAUnicodeName()
  {
    var fullName = Assert.IsType<FullName>(FullName.Create("  李 小龍  ").Value);

    Assert.Equal("李 小龍", fullName.Value);
  }

  [Fact]
  public void CreateRejectsNamesLongerThanOneHundredCharacters()
  {
    var result = FullName.Create(new string('a', 101));

    Assert.IsType<InvalidFullName>(result.Value);
  }
}
