using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPhysicalCalibrationTests
{
    [Fact]
    public void SeaRelativeCalibrationPreservesDatumAndBathymetry()
    {
        const long sea=240_000;
        Assert.Equal(sea-100_000,SuefHistoricalTerrainAudit.CalibrateLandHeight(sea-100_000,sea));
        Assert.Equal(sea,SuefHistoricalTerrainAudit.CalibrateLandHeight(sea,sea));
        Assert.Equal(sea+180_000,SuefHistoricalTerrainAudit.CalibrateLandHeight(sea+100_000,sea));
        Assert.Equal(sea+6_300_000,SuefHistoricalTerrainAudit.CalibrateLandHeight(sea+3_500_000,sea));
    }

    [Fact]
    public void ThermalResponseRecoversIntegerCoordinateWithoutDoubleRounding()
    {
        foreach(long sea in new[]{-200_000L,0L,240_000L})
        foreach(long start in new[]{0L,100_000L,1_000_000L,3_500_000L})
        for(long i=0;i<45;i++)
        {
            long original=sea+start+i;
            long calibrated=SuefHistoricalTerrainAudit.CalibrateLandHeight(original,sea);
            // Exercise the public temperature contract; World assembly's
            // internal helper is not part of the test assembly API.
            foreach(double latitude in new[]{0.0,0.1234567,-0.47,0.9})
            {
                Assert.Equal(ExperimentalGeographicTemperatureGenerator.ComputeRaw(latitude,original,true),
                    ExperimentalGeographicTemperatureGenerator.ComputeRaw(latitude,calibrated,true,sea));
                Assert.Equal(ExperimentalIceTemperatureComposer.ComputeRaw(latitude,original,543_217L,true),
                    ExperimentalIceTemperatureComposer.ComputeRaw(latitude,calibrated,543_217L,true,sea));
            }
        }
    }

    [Theory]
    [InlineData(-200_000L)]
    [InlineData(0L)]
    [InlineData(240_000L)]
    public void ClimateResponseRetainsSeaDatumAndMonotoneAltitudeCooling(long sea)
    {
        foreach(double latitude in new[]{-0.9,-0.3,0.0,0.3,0.9})
        foreach(long moisture in new[]{0L,500_000L,1_000_000L})
        {
            long prior=long.MaxValue;
            foreach(long relative in new[]{-100_000L,0L,1L,100_000L,300_000L,1_000_000L,3_500_000L})
            {
                long original=sea+relative;
                long height=SuefHistoricalTerrainAudit.CalibrateLandHeight(original,sea);
                long control=ExperimentalIceTemperatureComposer.ComputeRaw(latitude,original,moisture,true);
                long actual=ExperimentalIceTemperatureComposer.ComputeRaw(latitude,height,moisture,true,sea);
                Assert.Equal(control,actual);
                // The historical bathymetry term is not a monotone land
                // cooling law below raw zero; only assert monotonicity on
                // positive absolute elevations, where altitude cooling applies.
                if(original>=0L)
                {
                    Assert.True(actual<=prior);
                    prior=actual;
                }
            }
        }
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    [InlineData(123456789UL)]
    public void CalibratedKernelOwnsDisplayedHeightAndPhysicalResponses(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated);
        var oldConfig=config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefVolcanic};
        var previous=SuefNewGame.Prepare(oldConfig);
        var game=config.Start();
        var before=previous.Surface;
        var surface=game.Geography.Surface;
        var a=before.Source.World;
        var b=surface.Source.World;
        var p=before.Source.SharedRelief!;
        var q=surface.Source.SharedRelief!;
        long sea=a.SeaLevelRaw;
        Assert.Equal(sea,b.SeaLevelRaw);
        Assert.False(a.CalibratedRelief);Assert.True(b.CalibratedRelief);
        Assert.NotEqual(previous.PhysicalIdentity,game.Geography.PhysicalIdentity);
        var av=Assert.IsType<FoundationVolcanicProjection>(a.Volcanism);
        var bv=Assert.IsType<FoundationVolcanicProjection>(b.Volcanism);
        Assert.Equal(av.Field.Foci.ToArray(),bv.Field.Foci.ToArray());
        Assert.Equal(av.UpliftRaw.ToArray(),bv.UpliftRaw.ToArray());
        Assert.Equal(av.DepressionRaw.ToArray(),bv.DepressionRaw.ToArray());
        Assert.Equal(av.GeothermalMicro.ToArray(),bv.GeothermalMicro.ToArray());
        long F(long h)=>SuefHistoricalTerrainAudit.CalibrateLandHeight(h,sea);
        int land=0,changed=0,coldBefore=0,coldAfter=0;
        for(int i=0;i<a.Tiles.Count;i++)
        {
            var x=a.Tiles[i];var y=b.Tiles[i];
            Assert.Equal(F(x.ElevationRaw),y.ElevationRaw);
            Assert.Equal(y.ElevationRaw,q.Tiles[i].CenterRaw);
            Assert.Equal(F(p.Tiles[i].MinimumSampleRaw),q.Tiles[i].MinimumSampleRaw);
            Assert.Equal(F(p.Tiles[i].MaximumSampleRaw),q.Tiles[i].MaximumSampleRaw);
            Assert.Equal(x.MoistureRaw,y.MoistureRaw);
            // Fixed 5/9 thermal response, with rounding of the 9/5 physical height.
            Assert.Equal(x.TemperatureRaw,y.TemperatureRaw);
            Assert.Equal(x.ElevationRaw>sea,y.ElevationRaw>sea);
            if(x.ElevationRaw>sea)
            {
                land++;
                if(x.TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw)coldBefore++;
                if(y.TemperatureRaw<=SuefTerrainClassifier.FrozenLandTemperatureRaw)coldAfter++;
            }
            if(x.ElevationRaw!=y.ElevationRaw)changed++;
        }
        Assert.True(land>0&&changed>0);
        Assert.Equal(coldBefore,coldAfter);
        Assert.Equal(p.VertexElevationRaw.Select(F),q.VertexElevationRaw);
        var topology=b.PhysicalTopology;
        var policy=config.Rules.Logistics;
        var actual=new SuefBoundNaturalLogistics(game.Geography,policy);
        var flow=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        var environment=config.Rules.MilitaryUnits!.Environment!;
        int ground=0;
        ulong maxCost=0,maxConstruction=0;
        for(int i=0;i<p.Boundaries.Count;i++)
        {
            var x=p.Boundaries[i];var y=q.Boundaries[i];
            Assert.Equal(F(x.Quarter.HeightRaw),y.Quarter.HeightRaw);
            Assert.Equal(F(x.Midpoint.HeightRaw),y.Midpoint.HeightRaw);
            Assert.Equal(F(x.ThreeQuarter.HeightRaw),y.ThreeQuarter.HeightRaw);
            Assert.True(y.MinimumSampledVariationRaw>=x.MinimumSampledVariationRaw);
            if(surface.SurfaceAt(y.First)!=FoundationFineSurfaceKind.Land||
                surface.SurfaceAt(y.Second)!=FoundationFineSurfaceKind.Land)continue;
            var ta=b.Tiles[checked((int)y.First.Value-1)];
            var tb=b.Tiles[checked((int)y.Second.Value-1)];
            long variation=y.MinimumSampledVariationRaw,river=flow.GetValueOrDefault(y.Id);
            ulong nonChannel=policy.Operating.Ground(ta.TemperatureRaw,ta.MoistureRaw,tb.TemperatureRaw,tb.MoistureRaw,variation,0L);
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,y.Id);
            var stock=actual.NaturalStock(edge);
            Assert.Equal(nonChannel+policy.Operating.Transverse(river),stock.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(policy.Construction.LandCapitalReferenceMoneyMicro(variation,river),stock.NaturalConstructionCostMoneyMicro);
            Assert.Equal(SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(nonChannel,policy.Operating.LandBaseMicro,
                FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),
                surface.HasGameplayRiver(y.Id)),actual.MilitaryPhysicalEffortMicro(edge));
            Assert.Equal(SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(q.Tiles[checked((int)y.First.Value-1)].ReliefRaw,
                FoundationLandClimateResponse.ForestryFactorMicro(ta.TemperatureRaw,ta.MoistureRaw)),environment.Cover(surface,ta.Id));
            maxCost=Math.Max(maxCost,stock.FreePhysicalCostMicroPerWholeCargoUnit);
            maxConstruction=Math.Max(maxConstruction,stock.NaturalConstructionCostMoneyMicro ?? throw new InvalidOperationException("Missing land construction reference."));
            ground++;
        }
        Assert.True(ground>0);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Source.CoastalRunoffRaw);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(4_000_000L,surface.GameplayRiverCutoffRaw);
        Assert.Equal(8_000_000L,surface.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,surface.GameplayMouthCutoffRaw);
        var atlas=game.Geography.NaturalEnergy;
        var byEdge=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge);
        Assert.All(atlas.Rivers,r=>
        {
            var edge=byEdge[r.Edge].Residual;
            Assert.Equal(q.VertexElevationRaw[checked((int)edge.From.Value-1)]-
                q.VertexElevationRaw[checked((int)edge.To.Value-1)],r.HeadRaw);
        });
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        Assert.True(normal.CalibratedRelief);Assert.True(review.CalibratedRelief);
        Assert.All(review.Tiles,t=>Assert.Equal((long?)(b.Tiles[checked((int)t.State.Tile.FineStrategicCellId.Value-1)].ElevationRaw-sea),t.RelativeElevationRaw));
        Assert.All(review.PhysicalVertices,v=>Assert.Equal((long?)(q.VertexElevationRaw[checked((int)v.Id.Value-1)]-sea),v.RelativeElevationRaw));
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        game.Player.Advance();Assert.Equal(1UL,game.Player.Snapshot().Turn);
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_CALIBRATION seed={seed} land={land} frozen={coldBefore}/{coldAfter} peak={a.Tiles.Max(t=>t.ElevationRaw)-sea}/{b.Tiles.Max(t=>t.ElevationRaw)-sea} crossing_max={p.Boundaries.Max(e=>e.MinimumSampledVariationRaw)}/{q.Boundaries.Max(e=>e.MinimumSampledVariationRaw)} rivers={before.GameplayRivers.Count}/{surface.GameplayRivers.Count} runoff={before.Source.TotalLiquidRunoffRaw}/{surface.Source.TotalLiquidRunoffRaw} hydro={previous.NaturalEnergy.Rivers.Count}/{atlas.Rivers.Count} max_ground_cost={maxCost} max_construction={maxConstruction}"));
    }
}
