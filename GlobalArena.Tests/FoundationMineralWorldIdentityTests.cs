using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class FoundationMineralWorldIdentityTests
{
    private readonly ITestOutputHelper _output;
    public FoundationMineralWorldIdentityTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData(2, 20261012)]
    [InlineData(2, 20261014)]
    [InlineData(3, 20261012)]
    [InlineData(3, 20261014)]
    public void R238D4BVersionedIdentityBindsCompleteMineralGeography(int coarseM, int seedNumber)
    {
        ulong seed = checked((ulong)seedNumber);
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(coarseM, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence);
        var replay = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence);
        var v1 = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, host.Incidence, fine);
        var v2 = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, host.Incidence, fine);
        Assert.Equal(1, v1.FormatVersion);
        Assert.Equal(2, v2.FormatVersion);
        Assert.Equal(v1.LegacyStrategicSignature, v2.LegacyStrategicSignature);
        Assert.NotEqual(v1.Sha256Hex, v2.Sha256Hex);
        Assert.Equal(v1, FoundationFineFirstWorldgenCanonicalSignature.Compute(world, host.Incidence, replay));
        Assert.Equal(v2, FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, host.Incidence, replay));
        Assert.Equal(fine.MineralSignatureSha256Hex, replay.MineralSignatureSha256Hex);
        Assert.Matches("^[0-9a-f]{64}$", fine.MineralSignatureSha256Hex);
        Assert.Contains(fine.Minerals.Contributions, c => fine.SurfaceAtIndex(c.NodeIndex) != FoundationFineSurfaceKind.Land);
        var changedSea = FoundationFineFirstPhysicalGeography.Generate(world, host.Incidence, 45);
        Assert.Equal(fine.MineralField.Foci.ToArray(), changedSea.MineralField.Foci.ToArray());
        Assert.Equal(fine.Minerals.Contributions.ToArray(), changedSea.Minerals.Contributions.ToArray());
        Assert.NotEqual(fine.MineralSignatureSha256Hex, changedSea.MineralSignatureSha256Hex);
        var changedIdentity = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, host.Incidence, changedSea);
        Assert.NotEqual(v2, changedIdentity);

        var binding = RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, v2);
        Assert.True(binding.IsFineFirstWorld);
        Assert.True(binding.HasMineralWorldIdentity);
        Assert.Equal(1002, binding.WorldSignatureFormatVersion);
        Assert.Equal(v2.Sha256Hex, binding.WorldSignatureSha256Hex);
        Assert.False(RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, v1).HasMineralWorldIdentity);
        foreach (var forged in new[]
        {
            v2 with { FormatVersion = 1 },
            v2 with { FormatVersion = 99 },
            v2 with { Sha256Hex = v1.Sha256Hex },
            v2 with { FineTileCount = v2.FineTileCount + 1 },
            v2 with { FineParameters = new GoldbergParameters(1, 0) },
            changedIdentity
        })
            Assert.Throws<InvalidOperationException>(() =>
                RuntimeWorldBinding.FromFineFirst(world, host.Incidence, fine, forged));
        _output.WriteLine($"R238D4B_IDENTITY G{coarseM * 6}_seed{seed} {v1.Sha256Hex} {fine.MineralSignatureSha256Hex} {v2.Sha256Hex}");
    }
}
