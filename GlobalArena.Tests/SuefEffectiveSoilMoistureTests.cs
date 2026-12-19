using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefEffectiveSoilMoistureTests
{
    [Fact]
    public void SoilResponseCanReachSaturationAndIsAttenuatedByDrainageAndSnow()
    {
        long M(long flow,long relief=0,long retained=0,long snow=0)=>
            SuefEffectiveSoilMoisture.Resolve(300_000,flow,8_000_000,relief,retained,snow);
        Assert.Equal(300_000L,M(0));
        Assert.Equal(650_000L,M(8_000_000));
        Assert.True(M(8_000_000)>440_000L);
        Assert.True(M(16_000_000)>M(8_000_000));
        Assert.True(M(16_000_000,80_000)<M(16_000_000));
        Assert.True(M(16_000_000,0,0,500_000)<M(16_000_000));
        Assert.Equal(300_000L,M(long.MaxValue,0,1_000_000,1_000_000));
        Assert.Equal(1_000_000L,M(0,0,1_000_000));
        Assert.Equal(1_000_000L,M(long.MaxValue,0,1_000_000));
        Assert.Equal(1_000_000L,SuefEffectiveSoilMoisture.Resolve(1_000_000,long.MaxValue,8_000_000,0,1_000_000,0));
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void NativeSoilMoisturePreservesWaterFootprintsAndSharesConsumerField(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEffectiveMoisture);
        var game=config.Start();
        var s=game.Geography.Surface;
        var old=SuefRetentionIntegratedCandidate.Generate(s.Source,s.GeometryProfile,s.Loss.CoefficientRaw,
            overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,gameplayMouthCutoffRaw:16_000_000L,
            gameplayTributaryCutoffRaw:8_000_000L,lakeReceivingMouths:true,lakeOceanConnectedCutoff:true,lakeEquilibrium:true);
        Assert.Null(old.EffectiveSoilMoisture);
        Assert.NotNull(s.EffectiveSoilMoisture);
        Assert.Equal(old.Edges.ToArray(),s.Edges.ToArray());
        Assert.Equal(old.Geometry.Geometry.ToArray(),s.Geometry.Geometry.ToArray());
        Assert.Equal(old.Equilibrium!.Basins.ToArray(),s.Equilibrium!.Basins.ToArray());
        Assert.Equal(old.GameplayRivers.ToArray(),s.GameplayRivers.ToArray());
        Assert.Equal(old.Loss.Flow.CoastalRunoffRaw,s.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(old.Loss.Flow.TotalAppliedLossRaw,s.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Loss.Flow.CoastalRunoffRaw+s.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),game.Geography.PhysicalIdentity);
        SuefPhysicalGeographySignature.RequireExact(game.Geography.PhysicalIdentity,s);
        var world=s.Source.World;
        var topology=world.PhysicalTopology;
        var kinds=Enum.GetValues<SuefTerrainKind>();
        var before=kinds.ToDictionary(k=>k,k=>0);
        var after=kinds.ToDictionary(k=>k,k=>0);
        long added=0,maximum=0;
        int aboveFormerCap=0,saturatedBefore=0,saturatedAfter=0;
        long formerCappedTrees=0;
        int land=0,wetter=0,changed=0;
        long oldTrees=0,newTrees=0;
        var env=config.Rules.MilitaryUnits!.Environment!;
        foreach(var t in world.Tiles)
        {
            var id=t.Id.FineStrategicCellId;
            var a=old.TerrainAt(id);var b=s.TerrainAt(id);
            before[a]++;after[b]++;
            Assert.Equal(old.SurfaceAt(id),s.SurfaceAt(id));
            Assert.Equal(a==SuefTerrainKind.Wetland,b==SuefTerrainKind.Wetland);
            Assert.Equal(SuefRetentionTopologyAudit.IsLake(a),SuefRetentionTopologyAudit.IsLake(b));
            long m=s.EffectiveMoistureAt(id),delta=m-t.MoistureRaw;
            Assert.Equal(t.MoistureRaw,old.EffectiveMoistureAt(id));
            Assert.InRange(delta,0L,1_000_000L-t.MoistureRaw);
            if(s.SurfaceAt(id)!=FoundationFineSurfaceKind.Land){Assert.Equal(0L,delta);continue;}
            land++;added+=delta;maximum=Math.Max(maximum,delta);
            if(delta>(1_000_000L-t.MoistureRaw)/5)aboveFormerCap++;
            if(t.MoistureRaw==1_000_000L)saturatedBefore++;
            if(m==1_000_000L)saturatedAfter++;
            formerCappedTrees+=SuefLandCoverReading.FromClimate(t.MoistureRaw+delta/5,t.TemperatureRaw).RepresentativeTrees;
            if(delta>0)wetter++;
            if(a!=b)
            {
                changed++;
                Assert.Contains(a,new[]{SuefTerrainKind.AridPlain,SuefTerrainKind.GrasslandPlain,SuefTerrainKind.AridHill,
                    SuefTerrainKind.GrasslandHill,SuefTerrainKind.AridHighland});
            }
            var cover=SuefLandCoverReading.FromClimate(m,t.TemperatureRaw);
            oldTrees+=SuefLandCoverReading.FromClimate(t.MoistureRaw,t.TemperatureRaw).RepresentativeTrees;
            newTrees+=cover.RepresentativeTrees;
            Assert.Equal(SuefMilitaryEnvironmentPolicy.PhysicalCoverMicro(s.Source.SharedRelief!.Tiles[checked((int)id.Value-1)].ReliefRaw,
                cover.ForestMicro),env.Cover(s,t.Id));
        }
        Assert.True(wetter>0);
        Assert.True(aboveFormerCap>0);
        Assert.True(newTrees>=oldTrees);
        var policy=config.Rules.Logistics;
        var actual=new SuefBoundNaturalLogistics(game.Geography,policy);
        var flows=s.GameplayRivers.ToDictionary(e=>e.Residual.Edge,e=>e.Residual.FlowRaw);
        foreach(var e in s.Source.SharedRelief!.Boundaries)
        {
            if(s.SurfaceAt(e.First)!=FoundationFineSurfaceKind.Land||s.SurfaceAt(e.Second)!=FoundationFineSurfaceKind.Land)continue;
            var ta=world.Tiles[checked((int)e.First.Value-1)];
            var tb=world.Tiles[checked((int)e.Second.Value-1)];
            long river=flows.GetValueOrDefault(e.Id);
            ulong nonChannel=policy.Operating.Ground(ta.TemperatureRaw,s.EffectiveMoistureAt(e.First),
                tb.TemperatureRaw,s.EffectiveMoistureAt(e.Second),e.MinimumSampledVariationRaw,0L);
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,e.Id);
            var stock=actual.NaturalStock(edge);
            Assert.Equal(nonChannel+policy.Operating.Transverse(river),stock.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(nonChannel,policy.Operating.LandBaseMicro,
                FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw),
                FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw),s.HasGameplayRiver(e.Id)),
                actual.MilitaryPhysicalEffortMicro(edge));
        }
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        foreach(var t in review.Tiles)
        {
            var id=t.State.Tile.FineStrategicCellId;
            Assert.Equal(s.TerrainAt(id),t.State.Terrain);
            if(s.SurfaceAt(id)!=FoundationFineSurfaceKind.Land){Assert.Null(t.LandCover);continue;}
            Assert.Equal((SuefLandCoverReading?)SuefLandCoverReading.FromClimate(s.EffectiveMoistureAt(id),
                world.Tiles[checked((int)id.Value-1)].TemperatureRaw),t.LandCover);
        }
        Assert.Equal(s.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13D seed={seed} land={land} wetter={wetter} changed_terrain={changed} mean_delta={(double)added/land:F2} max_delta={maximum} trees={oldTrees}/{newTrees} former_capped_trees={formerCappedTrees} above_former_cap={aboveFormerCap} saturated={saturatedBefore}/{saturatedAfter} terrain_counts={string.Join(",",kinds.Select(k=>$"{k}:{before[k]}/{after[k]}"))} lakes={s.Geometry.Lakes.Count} rivers={s.GameplayRivers.Count} runoff={s.Source.TotalLiquidRunoffRaw}"));
        if(seed is 123456789UL or 20261013UL)
        {game.Player.Advance();Assert.Equal(1UL,game.Player.Snapshot().Turn);}
    }
}
