using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.ValueObjects;

public sealed class ProjectNameTests
{
  [Fact]
  public void CreateTrimsAndNormalizesAValidName()
  {
    var name = Assert.IsType<ProjectName>(ProjectName.Create("  Payments  ").Value);

    Assert.Equal("Payments", name.Value);
    Assert.Equal("PAYMENTS", name.NormalizedValue);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void CreateRejectsAnEmptyName(string? value)
  {
    Assert.IsType<InvalidProjectName>(ProjectName.Create(value).Value);
  }

  [Fact]
  public void CreateRejectsANameLongerThanOneHundredCharacters()
  {
    Assert.IsType<InvalidProjectName>(ProjectName.Create(new string('a', 101)).Value);
  }
}
