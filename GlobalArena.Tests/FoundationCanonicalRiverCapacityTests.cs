using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationCanonicalRiverCapacityTests
{
    [Fact]
    public void LinearCapacityIsFiniteMonotoneAndExplicitlyCalibrated()
    {
        Assert.Equal(25UL, FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(50, 100, 50));
        Assert.Equal(50UL, FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(100, 100, 50));
        Assert.Equal(100UL, FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(200, 100, 50));
        Assert.Equal(1UL, FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(1, 100, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(0, 100, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(1, 0, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(1, 100, ulong.MaxValue));
        Assert.Throws<OverflowException>(() =>
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(long.MaxValue, 1, ulong.MaxValue - 1));
    }

    [Fact]
    public void PotentialPreservesLegacyTopologyAndUsesIndependentPhysicalResources()
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var before = new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot);
        var policy = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var money = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var legacy = FoundationFineAquaticTopology.GenerateSpillThermal(world, incidence, fine);
        var preview = FoundationCanonicalRiverCapacityPreview.Generate(
            world, incidence, fine, policy, money, 1_000_000L, 500_000UL);
        var potential = preview.PotentialTopology;
        var thermal = FoundationFineRiverThermalNavigation.Generate(world, incidence, fine);
        Assert.True(potential.IsCanonicalRiverPotential);
        Assert.False(legacy.IsCanonicalRiverPotential);
        Assert.Equal(legacy.SourceIdentity, potential.SourceIdentity);
        Assert.Equal(thermal.SourceIdentity, potential.SourceIdentity);
        Assert.True(legacy.Locations.ToHashSet().IsSubsetOf(potential.Locations));
        Assert.True(legacy.Links.ToHashSet().IsSubsetOf(potential.Links));
        Assert.True(legacy.BankAccesses.ToHashSet().IsSubsetOf(potential.BankAccesses));
        var expected = thermal.Readings.Where(r => r.Kind != FoundationFineRiverKind.NotCanonized)
            .Select(r => FoundationAquaticLocation.River(r.Hydraulic.Edge.Flow.Edge)).ToHashSet();
        Assert.NotEmpty(expected);
        Assert.True(expected.SetEquals(potential.Locations.Where(n => n.Kind == FoundationAquaticLocationKind.RiverEdge)));
        Assert.Equal(expected.Count, preview.Reaches.Count);
        Assert.Equal(2 * expected.Count, preview.Reaches.SelectMany(r => new[] { r.FromHalf, r.ToHalf }).Distinct().Count());
        Assert.Equal(potential.BankAccesses.ToArray(), preview.NaturalPorts.Ports.Select(p => p.Access).ToArray());
        foreach (var reach in preview.Reaches)
        {
            var flow = reach.River.Hydraulic.Edge.Flow;
            Assert.Equal(new FoundationRiverHalfReachKey(flow.Edge, flow.From), reach.FromHalf);
            Assert.Equal(new FoundationRiverHalfReachKey(flow.Edge, flow.To), reach.ToHalf);
            Assert.NotEqual(reach.FromHalf, reach.ToHalf);
            Assert.Equal(FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(
                flow.FlowRaw, 1_000_000L, 500_000UL), reach.NaturalReferenceCargoMicro);
            Assert.InRange(reach.River.AvailabilityMicro, 0, FoundationFineRiverThermalNavigation.Scale);
            Assert.Equal(2, preview.NaturalPorts.Ports.Count(p =>
                p.Access.Water == FoundationAquaticLocation.River(flow.Edge)));
        }
        Assert.All(preview.NaturalPorts.Ports, p =>
        {
            Assert.Null(p.HypotheticalOwner);
            Assert.Equal(0UL, p.HypotheticalActivatedCapitalMicro);
            Assert.Equal(policy.Coast.CargoMicroAtReferenceLoad, p.ReferenceCargoMicro);
        });
        Assert.Equal(before, new CanonicalWorldStateHasher().Compute(demo.Session.Snapshot));
    }
}
