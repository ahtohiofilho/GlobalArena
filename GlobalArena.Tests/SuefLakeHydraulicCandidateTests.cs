using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeHydraulicCandidateTests
{
    [Fact]
    public void FiniteOutletRequiresHeadAndRisingWaterExpandsSurface()
    {
        var rating=new SuefOutletRating(100,100,100,0.5,0.5,100,100);
        var bands=new[]{new SuefLakeAreaBand(100,300,1_000_000,100)};
        Assert.Equal(0L,rating.CapacityAt(100));
        Assert.Equal(100L,rating.CapacityAt(200));
        var small=SuefLakeHydraulicCandidate.Solve(150,100,500,bands,rating);
        Assert.Equal(200L,small.LevelSumRaw);
        Assert.Equal(50L,small.LossRaw);
        Assert.Equal(100L,small.OutletRaw);
        Assert.Equal(500_000L,small.AreaMicro);
        var large=SuefLakeHydraulicCandidate.Solve(400,100,500,bands,rating);
        Assert.True(large.LevelSumRaw>small.LevelSumRaw);
        Assert.True(large.AreaMicro>small.AreaMicro);
        Assert.True(large.StorageSumRaw>small.StorageSumRaw);
        Assert.Equal(0L,large.UnresolvedRaw);
        Assert.Equal(400L,large.LossRaw+large.OutletRaw);
        var limited=SuefLakeHydraulicCandidate.Solve(150,100,150,bands,rating);
        Assert.True(limited.UnresolvedRaw>0);
        Assert.Equal(150L,limited.LossRaw+limited.OutletRaw+limited.UnresolvedRaw);
    }

    [Fact]
    public void WiderOrIncisedOutletNeedsLessHeadAndClosedLakeStillBalances()
    {
        var narrow=new SuefOutletRating(100,300,300,0.5,0.5,100,100);
        var wide=narrow with {FirstWidth=1.0,SecondWidth=1.0};
        var cut=narrow with {CrestSumRaw=50};
        Assert.True(wide.CapacityAt(200)>narrow.CapacityAt(200));
        Assert.True(cut.CapacityAt(200)>narrow.CapacityAt(200));
        var bands=new[]{new SuefLakeAreaBand(0,100,1_000_000,100)};
        var closed=SuefLakeHydraulicCandidate.Solve(50,0,500,bands,narrow);
        Assert.Equal(50L,closed.LevelSumRaw);
        Assert.Equal(50L,closed.LossRaw);
        Assert.Equal(0L,closed.OutletRaw);
        Assert.Equal(0L,closed.UnresolvedRaw);
        Assert.Equal(0L,SuefLakeHydraulicCandidate.Solve(0,0,500,bands,narrow).LevelSumRaw);
    }

    [Fact]
    public void ExistingEvaporationProxyRespondsToTemperatureAndIce()
    {
        const long coefficient=500_000L;
        long center=FoundationThermalRunoff.R243QCenterRaw;
        long cool=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,center-50_000L,coefficient);
        long mid=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,center,coefficient);
        long transitionWarm=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,center+50_000L,coefficient);
        Assert.True(cool<mid&&mid<transitionWarm);
        Assert.Equal(coefficient/2,mid);
        // The existing liquid-availability proxy saturates well before
        // warm climates; it is NOT a strictly increasing evaporation law.
        long mild=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,-200_000L,coefficient);
        long warm=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,800_000L,coefficient);
        Assert.Equal(coefficient,mild);
        Assert.Equal(coefficient,warm);
        long previous=0;
        for(long t=-1_000_000L;t<=1_000_000L;t+=10_000L)
        {
            long loss=SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater,t,coefficient);
            Assert.InRange(loss,previous,coefficient);
            previous=loss;
        }
        Assert.Equal(0L,SuefLakeLossCandidate.TileDemand(SuefTerrainKind.FrozenWater,800_000L,coefficient));
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void NativeFiniteOutletEstimateConservesSupplyWithoutChangingCanonicalPlanet(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture);
        var prepared=SuefNewGame.Prepare(config.World);
        var s=prepared.Surface;
        var rows=SuefLakeHydraulicCandidate.Evaluate(s);
        var eq=Assert.IsType<SuefLakeEquilibrium>(s.Equilibrium);
        var baseline=eq.Basins.ToDictionary(r=>r.Basin);
        Assert.Equal(eq.Basins.Count(r=>r.Balance.OutletRaw>0),rows.Count);
        Assert.NotEmpty(rows);
        foreach(var r in rows)
        {
            var original=baseline[r.Basin];
            var b=r.Candidate;
            Assert.Equal(original.Balance.SupplyRaw,b.SupplyRaw);
            Assert.Equal(original.Balance.OutletRaw,r.OriginalOutletRaw);
            Assert.Equal(original.Balance.AreaMicro,r.OriginalAreaMicro);
            Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw+b.UnresolvedRaw);
            Assert.Equal(0L,b.UnresolvedRaw);
            Assert.True(b.CapacityRaw>=b.OutletRaw);
            Assert.True(b.LevelSumRaw>original.SpillLevelSumRaw);
            Assert.True(b.AreaMicro>=r.OriginalAreaMicro);
            Assert.True(b.LossRaw>=original.Balance.LossRaw);
            Assert.True(b.OutletRaw<=r.OriginalOutletRaw);
            Assert.Equal(r.AlternativeSillSumRaw.HasValue&&b.LevelSumRaw>=r.AlternativeSillSumRaw.Value,r.RequiresTopologyReview);
        }
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Loss.Flow.CoastalRunoffRaw+s.Loss.Flow.TotalAppliedLossRaw);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,s);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_HYDRAULICS seed={seed} overflow_basins={rows.Count} topology_review={rows.Count(r=>r.RequiresTopologyReview)} area_growth={rows.Count(r=>r.Candidate.AreaMicro>r.OriginalAreaMicro)} additional_tiles={rows.Sum(r=>r.AdditionalCandidateTiles)} max_head={rows.Max(r=>r.Candidate.LevelSumRaw-r.OriginalLevelSumRaw)}"));
        var lakeCounts=s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .GroupBy(g=>g.Previous.Basin).ToDictionary(g=>g.Key,g=>g.Count());
        foreach(var r in rows.Where(r=>lakeCounts.GetValueOrDefault(r.Basin)>0&&lakeCounts.GetValueOrDefault(r.Basin)<=2)
            .OrderByDescending(r=>r.Candidate.SupplyRaw).Take(8))
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_HYDRAULIC_SMALL seed={seed} basin={r.Basin.Value} lake_tiles={lakeCounts[r.Basin]} supply={r.Candidate.SupplyRaw} area={r.OriginalAreaMicro}/{r.Candidate.AreaMicro} outflow={r.OriginalOutletRaw}/{r.Candidate.OutletRaw} head={r.Candidate.LevelSumRaw-r.OriginalLevelSumRaw} extra_tiles={r.AdditionalCandidateTiles} topology_review={r.RequiresTopologyReview}"));
    }
}
