using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMineralGeographyProjectionTests
{
    [Fact]
    public void R238AProfilesHaveStableIdentitiesAndDistinctDepositFootprints()
    {
        var profiles = FoundationMineralGeographyProjection.Profiles;
        Assert.Equal(12, profiles.Count);
        Assert.Equal(Enum.GetValues<FoundationMineralId>(), profiles.Select(p => p.Id).ToArray());
        Assert.All(profiles, p =>
        {
            Assert.InRange(p.CentersPerTenThousandLand, 1, 10000);
            Assert.InRange(p.RetentionPermille, 1, 1000);
            Assert.InRange(p.Radius, 1, 4);
        });
        var iron = profiles.Single(p => p.Id == FoundationMineralId.Iron);
        var gold = profiles.Single(p => p.Id == FoundationMineralId.Gold);
        var coal = profiles.Single(p => p.Id == FoundationMineralId.Coal);
        Assert.True(iron.CentersPerTenThousandLand > gold.CentersPerTenThousandLand);
        Assert.True(coal.Radius > gold.Radius);
        Assert.True(coal.RetentionPermille > gold.RetentionPermille);
    }

    [Fact]
    public void R238AProjectionUsesFineTopologyAndIsSeedDeterministic()
    {
        const ulong seed = 20261012UL;
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed(seed),
                WorldGenerationVersion.Initial, new GoldbergParameters(3, 0)),
            workersPerCivilization: 3);
        var fine = FoundationFineFirstPhysicalGeography.Generate(demo.Session.GeneratedWorld, demo.Incidence);
        var a = FoundationMineralGeographyProjection.Build(seed, fine, demo.Incidence);
        var b = FoundationMineralGeographyProjection.Build(seed, fine, demo.Incidence);
        var c = FoundationMineralGeographyProjection.Build(seed + 1, fine, demo.Incidence);
        Assert.Equal(fine.FineElevationRaw.Count, a.NodeCount);
        Assert.Equal(seed, a.Seed);

        var adjacent = Enumerable.Range(0, a.NodeCount).Select(_ => new List<int>()).ToArray();
        foreach (var edge in demo.Incidence.FineTopology.Edges)
        {
            int x = checked((int)edge.IncidentCellIds[0].Value - 1);
            int y = checked((int)edge.IncidentCellIds[1].Value - 1);
            adjacent[x].Add(y);
            adjacent[y].Add(x);
        }

        bool different = false, hasDeposit = false, hasEmptyLand = false, hasWater = false;
        foreach (var cell in demo.Incidence.FineTopology.Cells)
        {
            int i = checked((int)cell.Id.Value - 1);
            bool land = fine.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land;
            var node = new PhysicalTacticalTileId(demo.Incidence.Refinement.FineParameters, cell.Id);
            int occupied = 0;
            foreach (var p in FoundationMineralGeographyProjection.Profiles)
            {
                int value = a.GetGrade(i, p.Id);
                Assert.InRange(value, 0, FoundationMineralGeographyProjection.GradeScale);
                Assert.Equal(value, a.GetGrade(node, p.Id));
                Assert.Equal(value, b.GetGrade(i, p.Id));
                if (value != c.GetGrade(i, p.Id)) different = true;
                if (!land)
                {
                    hasWater = true;
                    Assert.Equal(0, value);
                }
                if (value > 0)
                {
                    occupied++;
                    hasDeposit = true;
                    // A low-grade cell cannot be a center; it must have a
                    // neighboring positive cell on its accepted deposit path.
                    if (value < 700_000)
                        Assert.Contains(adjacent[i], n => a.GetGrade(n, p.Id) > 0);
                }
            }
            if (land && occupied == 0) hasEmptyLand = true;
        }

        Assert.True(hasWater);
        Assert.True(hasDeposit);
        Assert.True(hasEmptyLand);
        Assert.True(different);
        Assert.Throws<ArgumentOutOfRangeException>(() => a.GetGrade(-1, FoundationMineralId.Gold));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.GetGrade(a.NodeCount, FoundationMineralId.Gold));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.GetGrade(0, (FoundationMineralId)0));
    }
}
