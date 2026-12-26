using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSparseRiversTests
{
    [Fact]
    public void ModerateDensityKeepsGeologicalHistoryWaterAndNaturalProduction()
    {
        const ulong seed=104729UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var options=config.World with {Regional=new GoldbergParameters(12,0)};
        var prior=SuefNewGame.PrepareMorphologyAudit(options,SuefPlanetMorphologyLab.Model.GeologicalHistory);
        var next=SuefNewGame.PrepareMorphologyAudit(options with {ModerateRiverDensity=true},
            SuefPlanetMorphologyLab.Model.GeologicalHistory);
        Assert.Equal(8_000_000L,prior.Surface.GameplayRiverCutoffRaw);
        Assert.Equal(16_000_000L,prior.Surface.GameplayTributaryCutoffRaw);
        Assert.Equal(32_000_000L,prior.Surface.GameplayMouthCutoffRaw);
        Assert.Equal(6_000_000L,next.Surface.GameplayRiverCutoffRaw);
        Assert.Equal(12_000_000L,next.Surface.GameplayTributaryCutoffRaw);
        Assert.Equal(24_000_000L,next.Surface.GameplayMouthCutoffRaw);
        Assert.NotEqual(prior.PhysicalIdentity,next.PhysicalIdentity);
        Assert.Equal(prior.Surface.Edges.ToArray(),next.Surface.Edges.ToArray());
        Assert.Equal(prior.Surface.EffectiveSoilMoisture!.ToArray(),next.Surface.EffectiveSoilMoisture!.ToArray());
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var a=SuefPreparedFaultWorld.Prepare(prior,true,calibration).PrepareConservedLakes();
        var b=SuefPreparedFaultWorld.Prepare(next,true,calibration).PrepareConservedLakes();
        Assert.Equal(a.Geography.SeaLevelRaw,b.Geography.SeaLevelRaw);
        Assert.Equal(a.GeologicalIncisions.ToArray(),b.GeologicalIncisions.ToArray());
        Assert.Equal(a.Retention.Balance.Flows.ToArray(),b.Retention.Balance.Flows.ToArray());
        Assert.Equal(a.Retention.Balance.Basins.ToArray(),b.Retention.Balance.Basins.ToArray());
        Assert.Equal(a.Retention.Balance.InputRaw,b.Retention.Balance.InputRaw);
        Assert.Equal(a.Retention.Balance.LossRaw,b.Retention.Balance.LossRaw);
        Assert.Equal(a.Retention.Balance.CoastalRaw,b.Retention.Balance.CoastalRaw);
        Assert.Equal(a.Soil.ToArray(),b.Soil.ToArray());
        Assert.Equal(a.ConservedLakes!.ProductiveArea.ToArray(),b.ConservedLakes!.ProductiveArea.ToArray());
        Assert.Equal(a.SlopeLossMicro.ToArray(),b.SlopeLossMicro.ToArray());
        Assert.NotEqual(a.Sha256Hex,b.Sha256Hex);
        var before=a.Rivers.Rivers.Select(r=>r.Flow.Link).ToHashSet();
        var after=b.Rivers.Rivers.Select(r=>r.Flow.Link).ToHashSet();
        Assert.True(after.IsProperSupersetOf(before));
        var oldOutput=SuefTierPrimaryProductionLab.Read(a,config.Rules.Production);
        var newOutput=SuefTierPrimaryProductionLab.Read(b,config.Rules.Production);
        for(int i=0;i<oldOutput.Count;i++)
        {
            Assert.Equal(oldOutput[i].Crops.ToArray(),newOutput[i].Crops.ToArray());
            Assert.Equal(oldOutput[i].Wood,newOutput[i].Wood);
            Assert.Equal(oldOutput[i].Stone,newOutput[i].Stone);
        }
        var canon=b.Rivers.Rivers.Select(r=>r.Flow.Link).ToHashSet();
        Assert.All(b.ConservedLakes.RiverReview.Reaches,r=>Assert.Contains(r.Link,canon));
        Console.WriteLine($"GA_SUEF_RIVER_DENSITY_PARITY seed={seed} physical=48 old={before.Count} new={after.Count} added={after.Count-before.Count} soil=true water=true crops=true wood=true stone=true");
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void HigherCanonicalThresholdsPreservePhysicalWaterAndSelectFewerReaches(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers);
        var prepared=SuefNewGame.Prepare(config.World);
        var sparse=prepared.Surface;
        Assert.True(sparse.Source.World.UsesConnectedOcean);
        // Reuse the exact physical source for the existing density control.
        // Only the gameplay selection arguments differ.
        var normal=SuefRetentionIntegratedCandidate.Generate(sparse.Source,config.World.Retention,
            config.World.RetentionLossRaw,overflowAtSpill:true,gameplayRiverCutoffRaw:4_000_000L,
            gameplayMouthCutoffRaw:16_000_000L,gameplayTributaryCutoffRaw:8_000_000L,
            lakeReceivingMouths:true,lakeOceanConnectedCutoff:true,lakeEquilibrium:true,effectiveSoilMoisture:true);
        Assert.Equal(8_000_000L,sparse.GameplayRiverCutoffRaw);
        Assert.Equal(16_000_000L,sparse.GameplayTributaryCutoffRaw);
        Assert.Equal(32_000_000L,sparse.GameplayMouthCutoffRaw);
        Assert.Equal(normal.Geometry.Geometry.ToArray(),sparse.Geometry.Geometry.ToArray());
        Assert.Equal(normal.Geometry.Lakes.ToArray(),sparse.Geometry.Lakes.ToArray());
        Assert.Equal(normal.Equilibrium!.Basins.ToArray(),sparse.Equilibrium!.Basins.ToArray());
        Assert.Equal(normal.Edges.ToArray(),sparse.Edges.ToArray());
        Assert.Equal(normal.EffectiveSoilMoisture!.ToArray(),sparse.EffectiveSoilMoisture!.ToArray());
        Assert.Equal(normal.ChangedTerrain.OrderBy(p=>p.Key.Value),sparse.ChangedTerrain.OrderBy(p=>p.Key.Value));
        Assert.Equal(normal.Loss.Flow.TotalAppliedLossRaw,sparse.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(normal.Loss.Flow.CoastalRunoffRaw,sparse.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(sparse.Source.TotalLiquidRunoffRaw,sparse.Loss.Flow.TotalAppliedLossRaw+sparse.Loss.Flow.CoastalRunoffRaw);
        Assert.NotEmpty(sparse.GameplayRivers);
        Assert.True(sparse.GameplayRivers.Count<normal.GameplayRivers.Count);
        Assert.All(sparse.GameplayRivers,row=>{
            var id=row.Residual.Edge;
            var mouth=sparse.ReceivingMouths[id];
            long required=mouth.Lake&&sparse.LakeOceanConnection!.ConnectedInlets.Contains(mouth.TerminalEdge)?16_000_000L:32_000_000L;
            Assert.True(row.Residual.FlowRaw>=8_000_000L);
            Assert.True(mouth.TerminalFlowRaw>=required);
            Assert.True(mouth.BranchFlowRaw>=16_000_000L);
            Assert.True(normal.HasGameplayRiver(id));
        });
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,sparse);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(normal),prepared.PhysicalIdentity);
        var terminalIds=sparse.Loss.Flow.Vertices.Where(v=>v.IsCoastalTerminal).Select(v=>v.Vertex).ToHashSet();
        int OceanMouths(SuefRetentionIntegratedCandidate s)=>s.GameplayRivers.Count(r=>terminalIds.Contains(r.Residual.To));
        int LakeMouths(SuefRetentionIntegratedCandidate s)=>s.GameplayRivers.Count(r=>s.LakeCourseBoundaries!.Inlets.Contains(r.Residual.Edge));
        int Branches(SuefRetentionIntegratedCandidate s)=>s.GameplayRivers.GroupBy(r=>r.Residual.To).Sum(g=>Math.Max(0,g.Count()-1));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_SPARSE_RIVERS seed={seed} reaches={normal.GameplayRivers.Count}/{sparse.GameplayRivers.Count} ocean_mouths={OceanMouths(normal)}/{OceanMouths(sparse)} lake_mouths={LakeMouths(normal)}/{LakeMouths(sparse)} junction_branches={Branches(normal)}/{Branches(sparse)} connected_lakes={normal.LakeOceanConnection!.ConnectedLakes.Count}/{sparse.LakeOceanConnection!.ConnectedLakes.Count} lake_tiles={sparse.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))} raw_edges={sparse.Edges.Count}"));
        if(seed==123456789UL)
        {
            var game=config.Start();
            Assert.Equal(prepared.PhysicalIdentity,game.Geography.PhysicalIdentity);
            var normalMap=game.Player.Map(1_000_000L);
            var review=game.Player.ReviewGeography(1_000_000L,normalMap);
            Assert.Equal(sparse.GameplayRivers.Select(r=>r.Residual.Edge).OrderBy(e=>e.Value),
                review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId).OrderBy(e=>e.Value));
            game.Player.Advance();
            Assert.Equal(1UL,game.Player.Snapshot().Turn);
        }
    }
}
