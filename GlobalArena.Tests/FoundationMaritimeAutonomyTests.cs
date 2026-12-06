using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMaritimeAutonomyTests
{
    [Fact]
    public void CandidateAndReducedLawPreserveCapitalResponseAndNoHardRange()
    {
        const ulong scale = FoundationMaritimeAutonomyPreview.CapabilityScale;
        var full = FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy;
        var reduced = FoundationMaritimeAutonomyLaw.OriginCapabilityInRateOnly;
        Assert.Equal(scale, FoundationMaritimeAutonomyPreview.Capability(0, 100));
        Assert.Equal(2UL * scale, FoundationMaritimeAutonomyPreview.Capability(300, 100));
        ulong Quote(ulong d, ulong f, FoundationMaritimeAutonomyLaw law) =>
            FoundationMaritimeAutonomyPreview.Quote(25_000, d, 20, f, law);
        Assert.Equal(0UL, Quote(0, scale, full));
        Assert.Equal(1_000_000UL, Quote(20, scale, full));
        Assert.Equal(Quote(20, scale, full), Quote(20, scale, reduced));
        Assert.Equal(375_000UL, Quote(20, 2 * scale, full));
        Assert.Equal(500_000UL, Quote(20, 2 * scale, reduced));
        Assert.True(Quote(200, scale, full) > 10 * Quote(20, scale, full));
        for (ulong d = 1; d <= 200; d++)
        {
            Assert.True(Quote(d, scale, full) > Quote(d - 1, scale, full));
            Assert.True(Quote(d, 2 * scale, full) < Quote(d, scale, full));
            Assert.True(Quote(d, 2 * scale, full) <= Quote(d, 2 * scale, reduced));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => FoundationMaritimeAutonomyPreview.Quote(1, 1, 0, scale, full));
        Assert.Throws<OverflowException>(() => FoundationMaritimeAutonomyPreview.Quote(ulong.MaxValue, ulong.MaxValue, 1, scale, full));
    }

    [Fact]
    public void SignedCoastalLegUsesExactSeaWitnessAndOnlyOriginCapitalForService()
    {
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = host.Session.GeneratedWorld;
        var incidence = host.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.Compute(world, incidence, fine);
        var red = new CivilizationId(1UL);
        var blue = new CivilizationId(2UL);
        var operating = new FoundationNaturalTransportSeedingPolicy(
            new(250_000UL, 1_000_000UL), new(500_000UL, 500_000UL),
            new(25_000UL, ulong.MaxValue), 10_000UL);
        var monetary = new FoundationMonetaryConstructionPolicy(
            2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL);
        var natural = FoundationPhysicalNaturalTransportSeeder.PreviewFineFirst(world, incidence, fine, operating, monetary);
        var snapshot = host.Snapshot.PromoteFineFirstBeforeTransport(world, incidence, fine, signature)
            .DeployInitialFineFirstPhysicalTransport(natural.Transport, world, incidence, fine, signature)
            .DeployInitialTreasury(CivilizationTreasuryRuntimeState.CreateOpening(new[]
            {
                (red, 1_000_000_000_000UL), (blue, 1_000_000_000_000UL)
            }));
        var hasher = new CanonicalWorldStateHasher();
        var before = hasher.Compute(snapshot);
        FoundationMaritimeLegIndex Index(WorldState s) => FoundationMaritimeLegIndex.FromSnapshot(s, world,
            incidence, fine, operating, monetary, red, 20, FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        var index = Index(snapshot);
        var sea = index.Graph.Links.Where(l => l.A.Kind == FoundationMixedLocationKind.SeaTile &&
            l.B.Kind == FoundationMixedLocationKind.SeaTile).ToArray();
        // Independent oracle: repeated simultaneous edge relaxation.
        Dictionary<ulong, int> Oracle(ulong source)
        {
            var distances = new Dictionary<ulong, int> { [source] = 0 };
            while (true)
            {
                var next = new Dictionary<ulong, int>(distances);
                foreach (var l in sea)
                {
                    if (distances.TryGetValue(l.A.Ordinal, out int a) &&
                        a + 1 < next.GetValueOrDefault(l.B.Ordinal, int.MaxValue)) next[l.B.Ordinal] = a + 1;
                    if (distances.TryGetValue(l.B.Ordinal, out int b) &&
                        b + 1 < next.GetValueOrDefault(l.A.Ordinal, int.MaxValue)) next[l.A.Ordinal] = b + 1;
                }
                if (next.Count == distances.Count && next.All(p => distances.GetValueOrDefault(p.Key, int.MaxValue) == p.Value))
                    return next;
                distances = next;
            }
        }
        // Select a connected pair without assuming a particular port ID.
        var origin = index.Ports.First(p => sea.Any(l => l.A.Ordinal == p.Water.Ordinal || l.B.Ordinal == p.Water.Ordinal));
        var oracle = Oracle(origin.Water.Ordinal);
        var destinations = index.Ports.Where(p => p.Land != origin.Land &&
            oracle.GetValueOrDefault(p.Water.Ordinal) > 0).OrderByDescending(p => oracle[p.Water.Ordinal]).ToArray();
        Assert.NotEmpty(destinations);
        var destination = destinations[0];
        var quote = index.Quote(origin, destination)!;
        Assert.NotNull(quote);
        Assert.Equal(2UL * (ulong)oracle[destination.Water.Ordinal], quote.DistanceHalfEdges);
        var at = origin.Water.Ordinal;
        foreach (var link in quote.SeaWitness)
        {
            Assert.Contains(link, sea);
            Assert.True(link.A.Ordinal == at || link.B.Ordinal == at);
            at = link.A.Ordinal == at ? link.B.Ordinal : link.A.Ordinal;
        }
        Assert.Equal(destination.Water.Ordinal, at);
        Assert.Equal(1, index.SearchCount);
        Assert.Equal(oracle.Count, index.LastVisitedSeaTiles);
        var repeated = index.Quote(origin, destination)!;
        Assert.Equal(quote.TotalHalfMicro, repeated.TotalHalfMicro);
        Assert.Equal(quote.SeaWitness.ToArray(), repeated.SeaWitness.ToArray());
        foreach (var p in destinations.Take(3)) Assert.NotNull(index.Quote(origin, p));
        Assert.Equal(1, index.SearchCount);

        var port = index.Graph.Links.Single(l => l.PortAccess == origin);
        var id = port.InventoryEdge!.Value;
        var asset = snapshot.Transport.Edges.Single(e => e.Edge == id);
        var invested = snapshot.RecordMonetaryInfrastructureInvestment(blue, id,
            checked(3UL * asset.NaturalConstructionCostMoneyMicro!.Value));
        var funded = Index(invested);
        var forward = funded.Quote(origin, destination)!;
        var reverse = funded.Quote(destination, origin)!;
        Assert.Equal(2UL * FoundationMaritimeAutonomyPreview.CapabilityScale, forward.OriginCapabilityMicro);
        Assert.Equal(FoundationMaritimeAutonomyPreview.CapabilityScale, reverse.OriginCapabilityMicro);
        Assert.Equal(quote.DistanceHalfEdges, forward.DistanceHalfEdges);
        Assert.Equal(quote.DistanceHalfEdges, reverse.DistanceHalfEdges);
        Assert.True(forward.SeaPhysicalHalfMicro < quote.SeaPhysicalHalfMicro);
        Assert.Equal(quote.SeaPhysicalHalfMicro, reverse.SeaPhysicalHalfMicro);
        Assert.Equal(quote.ArrivalPhysicalHalfMicro, forward.ArrivalPhysicalHalfMicro);
        Assert.Equal(forward.DeparturePhysicalHalfMicro, reverse.ArrivalPhysicalHalfMicro);
        Assert.Equal(forward.DepartureTariffHalfMicro, reverse.ArrivalTariffHalfMicro);
        Assert.Equal(before, hasher.Compute(snapshot));
    }
}
