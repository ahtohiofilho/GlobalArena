using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationIndependentCommodityDemandTests
{
    [Fact]
    public void R238E1AAddingMineralsDoesNotRedistributeAnyExistingDemand()
    {
        var eight = Enumerable.Range(1, 8).Select(i => new CommodityId((uint)i)).ToArray();
        var twenty = eight.Concat(FoundationMineralCommodityCatalog.Commodities).ToArray();
        var oldPolicy = FoundationIndependentCommodityDemand.Create(eight);
        var newPolicy = FoundationIndependentCommodityDemand.Create(twenty);
        Assert.Equal(8, oldPolicy.Commodities.Count());
        Assert.Equal(20, newPolicy.Commodities.Count());
        foreach (var profile in Enum.GetValues<FoundationPhysicalDemandProfile>())
        {
            Assert.All(eight, item => Assert.Equal(1_000_000UL, oldPolicy.IntensityMicroPerWorker(profile, item)));
            Assert.All(twenty, item => Assert.Equal(1_000_000UL, newPolicy.IntensityMicroPerWorker(profile, item)));
        }
        var host = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(20261012UL), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var snapshot = host.Snapshot;
        var slices = snapshot.Workers.Workers.SelectMany(w =>
        {
            var node = w.TacticalTileId!.Value;
            var neighbor = host.Incidence.FineTopology.Cells[checked((int)node.FineStrategicCellId.Value - 1)].AdjacentCellIds.First();
            var next = new PhysicalTacticalTileId(node.FineGoldbergParameters, neighbor);
            return new[]
            {
                new FoundationWorkerTemporalNodeSlice(w.Id, node, 400_000U, 400_000U,
                    PhysicalWorkerActivity.Producing, PhysicalWorkerOccupation.Agriculture),
                new FoundationWorkerTemporalNodeSlice(w.Id, next, 600_000U, 0U,
                    PhysicalWorkerActivity.Traveling, PhysicalWorkerOccupation.Unassigned)
            };
        }).ToArray();
        var oldReport = FoundationPhysicalPresenceDemographicProjector.Project(snapshot, slices, oldPolicy);
        var newReport = FoundationPhysicalPresenceDemographicProjector.Project(snapshot, slices, newPolicy);
        Assert.Equal(oldReport.Demand.ToArray(), newReport.Demand.Where(d => d.Commodity.Value <= 8U).ToArray());
        foreach (var w in snapshot.Workers.Workers)
        {
            var workerSlices = slices.Where(s => s.Worker == w.Id).ToArray();
            foreach (var slice in workerSlices)
            {
                ulong expected = (ulong)((UInt128)w.DemandMultiplierMicro * slice.PresenceMicro / 1_000_000UL);
                var rows = newReport.Demand.Where(d => d.Owner == w.Owner && d.Node == slice.Node).ToArray();
                Assert.Equal(20, rows.Length);
                Assert.All(rows, r => Assert.Equal(expected, r.DemandMicro));
            }
        }
    }
}
