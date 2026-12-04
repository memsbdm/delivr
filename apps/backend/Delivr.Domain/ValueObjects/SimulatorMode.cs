using OneOf;

namespace Delivr.Domain.ValueObjects;

public sealed record InvalidSimulatorMode;

public sealed record SimulatorMode
{
  public string Value { get; }
  private SimulatorMode(string value) => Value = value;

  public static OneOf<SimulatorMode, InvalidSimulatorMode> Create(string? value) =>
      value is "200" or "400" or "500" or "timeout" or "retry-after"
          ? new SimulatorMode(value)
          : new InvalidSimulatorMode();
}
