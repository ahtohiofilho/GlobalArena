using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMountainMorphologyTests
{
    [Fact]
    public void MorphologyGatePreservesLowlandAndBoundsHighlandContrast()
    {
        const long sea=100_000;
        foreach(long h in new[]{-500_000L,0L,100_000L,300_000L,450_000L,600_000L,800_000L})
        {
            long original=sea+h;
            long amplified=SuefHistoricalTerrainAudit.AmplifyMountainHeight(original,sea,true);
            long Shape(double d)=>SuefHistoricalTerrainAudit.ReshapeMountainHeight(original,amplified,sea,d);
            Assert.Equal(amplified,Shape(0));
            Assert.True(Shape(-1)<=Shape(0)&&Shape(0)<=Shape(1));
            if(h<=300_000){Assert.Equal(amplified,Shape(-1));Assert.Equal(amplified,Shape(1));}
            else
            {
                Assert.InRange(Shape(-100)-sea,(amplified-sea)*7/10,amplified-sea);
                Assert.InRange(Shape(100)-sea,amplified-sea,(amplified-sea)*13/10+1);
            }
        }
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void ReshapeOnlyHighTerrainAndRecomputeNativeGeography(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountainRidges);
        var control=SuefNewGame.Prepare(config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains}).Surface;
        var game=config.Start();
        var surface=game.Geography.Surface;
        var a=control.Source.World;
        var b=surface.Source.World;
        var sea=a.SeaLevelRaw;
        Assert.Equal(sea,b.SeaLevelRaw);
        Assert.Equal(4_000_000L,surface.GameplayRiverCutoffRaw);
        Assert.Equal(8_000_000L,surface.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,surface.GameplayMouthCutoffRaw);
        long gate=SuefHistoricalTerrainAudit.AmplifyMountainHeight(sea+300_000,sea,true);
        int protectedCenters=0,changedCenters=0,raised=0,lowered=0;
        void Compare(long before,long after)
        {
            Assert.Equal(before>sea,after>sea);
            if(before<=gate)Assert.Equal(before,after);
            else Assert.InRange(after-sea,(before-sea)*7/10,(before-sea)*13/10+1);
        }
        var p=control.Source.SharedRelief!;
        var q=surface.Source.SharedRelief!;
        for(int i=0;i<a.Tiles.Count;i++)
        {
            long x=a.Tiles[i].ElevationRaw,y=b.Tiles[i].ElevationRaw;
            Compare(x,y);
            Assert.Equal(a.Tiles[i].MoistureRaw,b.Tiles[i].MoistureRaw);
            Assert.Equal(y,q.Tiles[i].CenterRaw);
            if(x<=gate)protectedCenters++;
            if(x!=y)changedCenters++;
            if(y>x)raised++;
            if(y<x)lowered++;
        }
        Assert.True(protectedCenters>0&&changedCenters>0&&raised>0&&lowered>0);
        for(int i=0;i<p.VertexElevationRaw.Count;i++)Compare(p.VertexElevationRaw[i],q.VertexElevationRaw[i]);
        for(int i=0;i<p.Boundaries.Count;i++)
        {
            Compare(p.Boundaries[i].Quarter.HeightRaw,q.Boundaries[i].Quarter.HeightRaw);
            Compare(p.Boundaries[i].Midpoint.HeightRaw,q.Boundaries[i].Midpoint.HeightRaw);
            Compare(p.Boundaries[i].ThreeQuarter.HeightRaw,q.Boundaries[i].ThreeQuarter.HeightRaw);
        }
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Source.CoastalRunoffRaw);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,
            surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.All(game.Geography.NaturalEnergy.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge)));
        var topology=a.PhysicalTopology;
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        var high=topology.Cells.Where(c=>a.Tiles[I(c.Id)].ElevationRaw>gate).ToArray();
        double Contrast(SuefFineTerrainCandidate w)=>high.Average(c=>Math.Abs(w.Tiles[I(c.Id)].ElevationRaw-
            c.AdjacentCellIds.Average(n=>(double)w.Tiles[I(n)].ElevationRaw)));
        double Anisotropy(SuefFineTerrainCandidate w)=>high.Average(c=>
        {
            long center=w.Tiles[I(c.Id)].ElevationRaw;
            var differences=c.AdjacentCellIds.Select(n=>(double)Math.Abs(w.Tiles[I(n)].ElevationRaw-center)).ToArray();
            return differences.Max()-differences.Min();
        });
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13B2 seed={seed} protected_centers={protectedCenters} changed_centers={changedCenters} raised={raised} lowered={lowered} peak={a.Tiles.Max(t=>t.ElevationRaw)-sea}/{b.Tiles.Max(t=>t.ElevationRaw)-sea} high_curvature={Contrast(a):F1}/{Contrast(b):F1} neighbor_spread={Anisotropy(a):F1}/{Anisotropy(b):F1} rivers={control.GameplayRivers.Count}/{surface.GameplayRivers.Count} runoff={control.Source.TotalLiquidRunoffRaw}/{surface.Source.TotalLiquidRunoffRaw}"));
        game.Player.Advance();
        Assert.Equal(1UL,game.Player.Snapshot().Turn);
    }
}
