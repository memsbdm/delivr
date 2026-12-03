using Delivr.Domain.ValueObjects;

namespace Delivr.UnitTests.Domain.ValueObjects;

public sealed class DestinationUrlTests
{
  [Theory]
  [InlineData("http://hooks.example.com/events")]
  [InlineData("https://localhost/events")]
  [InlineData("https://service.local/events")]
  [InlineData("https://10.0.0.1/events")]
  [InlineData("https://127.0.0.1/events")]
  [InlineData("https://169.254.169.254/latest/meta-data")]
  [InlineData("https://192.168.1.4/events")]
  [InlineData("https://[::1]/events")]
  [InlineData("https://[fc00::1]/events")]
  [InlineData("https://user:secret@hooks.example.com/events")]
  public void RejectsNonHttpsAndObviouslyNonPublicTargets(string value)
  {
    Assert.IsType<InvalidDestinationUrl>(DestinationUrl.Create(value).Value);
  }

  [Theory]
  [InlineData("https://hooks.example.com/events")]
  [InlineData("https://8.8.8.8/events")]
  [InlineData("https://100.63.255.255/events")]
  [InlineData("https://100.128.0.0/events")]
  [InlineData("https://172.15.255.255/events")]
  [InlineData("https://172.32.0.0/events")]
  [InlineData("https://192.0.1.1/events")]
  [InlineData("https://[::ffff:8.8.8.8]/events")]
  [InlineData("https://[2001:4860:4860::8888]/events")]
  [InlineData("https://[2606:4700:4700::1111]/events")]
  public void AcceptsPublicHttpsTargets(string value)
  {
    Assert.IsType<DestinationUrl>(DestinationUrl.Create(value).Value);
  }
}
