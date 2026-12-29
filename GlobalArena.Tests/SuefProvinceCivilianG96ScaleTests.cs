namespace GlobalArena.Tests;

// Explicitly selected diagnostic of the current civilian hybrid candidate.
// The historical coupled energy/industry test remains independently callable.
public sealed class SuefProvinceCivilianG96ScaleTests
{
    [Fact]
    public void MeasureCivilianHybridG96Scale()
        =>SuefProvinceCoupledG96ScaleTests.Measure(true);
}
