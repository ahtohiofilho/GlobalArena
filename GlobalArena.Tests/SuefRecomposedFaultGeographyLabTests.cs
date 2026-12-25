using GlobalArena.Simulation.Foundation;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedFaultGeographyLabTests
{
    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    [InlineData(20261013UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(20261014UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    [InlineData(314159265UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void RecomposeClimateAndCoastBeforeRoutingWithoutForcingWaterfalls(ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var surface=prepared.Surface;var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var geometry=prepared.PhysicalGeometry;long sea=world.SeaLevelRaw;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var off=SuefPreparedFaultWorld.Prepare(prepared,false);
        long disabledMs=clock.ElapsedMilliseconds;
        clock.Restart();
        var on=SuefPreparedFaultWorld.Prepare(prepared,true);
        long enabledMs=clock.ElapsedMilliseconds;
        var plain=off.Relief;var faulted=on.Relief;
        long loss=surface.Loss.CoefficientRaw;
        var control=off.Geography;
        var ordinarySampled=SuefRecomposedFaultGeographyLab.Read(source,geometry,plain,loss,true);
        var shifted=on.Geography;
        clock.Restart();
        var offConsumers=new SuefPreparedFaultConsumers(off,config.Rules,100_000);
        var onConsumers=new SuefPreparedFaultConsumers(on,config.Rules,100_000);
        long consumerMs=clock.ElapsedMilliseconds;
        Assert.Same(prepared,on.Donor);Assert.Same(on,onConsumers.World);
        Assert.NotEqual(off.Sha256Hex,on.Sha256Hex);
        Assert.Equal(64,on.Sha256Hex.Length);
        var onBinding=onConsumers.Binding;var offBinding=offConsumers.Binding;
        var nativeBinding=RuntimeWorldBinding.FromSuef(prepared);
        Assert.Equal(SuefRecomposedGeographyBinding.SignatureFormatVersion,onBinding.FormatVersion);
        Assert.NotEqual(nativeBinding.WorldSignatureFormatVersion,onBinding.FormatVersion);
        Assert.NotEqual(nativeBinding.WorldSignatureSha256Hex,onBinding.Sha256Hex);
        Assert.NotEqual(nativeBinding.WorldSignatureSha256Hex,offBinding.Sha256Hex);
        Assert.Equal(64,onBinding.Sha256Hex.Length);
        Assert.Equal(on.Sha256Hex,onBinding.PhysicalSha256Hex);
        Assert.Equal(topology.Parameters,onBinding.PhysicalParameters);
        Assert.Equal(prepared.RegionalTopology.Parameters,onBinding.RegionalParameters);
        Assert.NotEqual(offBinding,onBinding);
        Assert.Throws<InvalidOperationException>(()=>onBinding.RequireExact(offBinding));
        onBinding.RequireExact(SuefRecomposedGeographyBinding.FromPrepared(on));
        // One independent repeated composition verifies reproducibility
        // without doubling the cost of every audit case.
        if(model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var repeated=SuefPreparedFaultWorld.Prepare(prepared,true);
            Assert.Equal(on.Sha256Hex,repeated.Sha256Hex);
            onBinding.RequireExact(SuefRecomposedGeographyBinding.FromPrepared(repeated));
            // Same physical field with a different regional resolution.
            // Only the session identity changes, not the physical digest.
            var regional=prepared.RegionalTopology.Parameters;
            // Derive a genuinely different resolution from the actual fixture.
            var otherDonor=SuefPreparedWorldGeography.Prepare(surface,
                new GoldbergParameters(checked(regional.M+1),regional.N));
            Assert.NotEqual(prepared.RegionalTopology.Parameters,otherDonor.RegionalTopology.Parameters);
            var otherWorld=SuefPreparedFaultWorld.Prepare(otherDonor,true);
            var otherBinding=SuefRecomposedGeographyBinding.FromPrepared(otherWorld);
            Assert.Equal(onBinding.PhysicalSha256Hex,otherBinding.PhysicalSha256Hex);
            Assert.NotEqual(onBinding.Sha256Hex,otherBinding.Sha256Hex);
            Assert.Throws<InvalidOperationException>(()=>onBinding.RequireExact(otherBinding));
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_PREPARED_FAULT seed={seed} model={model} disabled_ms={disabledMs} enabled_ms={enabledMs} both_consumer_ms={consumerMs} centers={faulted.ChangedCenterCount} common={faulted.CommonOverrideCount} split={faulted.SplitEdgeCount} nodes={shifted.Graph.Nodes.Count} links={shifted.Graph.Links.Count} digest={on.Sha256Hex}"));
        int I(StrategicCellId id)=>checked((int)id.Value-1);
        for(int i=0;i<world.Tiles.Count;i++)
        {
            var old=world.Tiles[i];var t=control.Tiles[i];
            Assert.Equal(old.ElevationRaw,t.ElevationRaw);
            Assert.Equal(old.TemperatureRaw,t.TemperatureRaw);
            Assert.Equal(old.MoistureRaw,t.MoistureRaw);
            Assert.Equal(old.SurfaceCandidate,t.Surface);
            Assert.Equal(source.TileLiquidRunoffRaw[i],t.LiquidRunoffRaw);
        }
        Assert.Equal(source.TotalLiquidRunoffRaw,control.Balance.InputRaw);
        foreach(var n in control.Graph.Nodes)
        {
            Assert.Equal(source.VertexLocalRunoffRaw[checked((int)n.Vertex.Value-1)],control.Graph.Sources[n.Index]);
            Assert.Equal(source.SpillLevelsSumRaw[n.Vertex],control.Drainage.EscapeLevels[n.Index]);
        }
        foreach(var r in new[]{control,ordinarySampled,shifted})
        {
            Assert.Equal(r.Tiles.Sum(t=>t.LiquidRunoffRaw),r.Balance.InputRaw);
            Assert.Equal(r.Balance.InputRaw,r.Balance.CoastalRaw+r.Balance.LossRaw);
            Assert.Equal(r.Graph.Nodes.Count,r.Drainage.ReachedNodes);
            Assert.Equal(r.Ocean.Count,r.Tiles.Count(t=>t.Surface!=FoundationFineSurfaceKind.Land));
            Assert.All(r.Tiles,t=>{
                Assert.Equal(r.Ocean.Contains(t.Cell),t.Surface!=FoundationFineSurfaceKind.Land);
                if(r.Ocean.Contains(t.Cell)){Assert.True(t.ElevationRaw<=sea);Assert.Equal(0L,t.LiquidRunoffRaw);}
                Assert.Equal(world.Tiles[I(t.Cell)].MoistureRaw,t.MoistureRaw);
            });
            Assert.All(r.WholeTiles.Values.SelectMany(t=>t),id=>Assert.False(r.Ocean.Contains(id)));
        }
        var split=faulted.SplitEdges.ToHashSet();
        var gate=SuefTierDropMaterializationAudit.Read(shifted.Graph,shifted.Balance,surface.GameplayRiverCutoffRaw!.Value,split);
        var earlier=SuefTierDropMaterializationAudit.Read(shifted.Graph,shifted.Balance,4_000_000,split);
        int Diff(IReadOnlySet<StrategicCellId> a,IReadOnlySet<StrategicCellId> b)=>a.Except(b).Count()+b.Except(a).Count();
        int coast=0,resolvedCoast=0,land=0;
        foreach(var e in split.Select(id=>topology.Edges[checked((int)id.Value-1)]))
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var sa=shifted.Tiles[I(a)].Surface;var sb=shifted.Tiles[I(b)].Surface;
            if(sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.Land)land++;
            else if((sa==FoundationFineSurfaceKind.Land&&sb==FoundationFineSurfaceKind.OpenWater)||
                (sb==FoundationFineSurfaceKind.Land&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                coast++;var dry=sa==FoundationFineSurfaceKind.Land?a:b;var wet=dry==a?b:a;
                Assert.True(shifted.Ocean.Contains(wet));
                if(SuefFaultQuadraticResistance.Coast(faulted.Bank(e.Id,dry),faulted.Bank(e.Id,wet),
                    faulted.Center(dry),sea,100_000).HasValue)resolvedCoast++;
            }
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_RECOMPOSE seed={seed} model={model} ocean_control={control.Ocean.Count} ocean_sampled_plain={ordinarySampled.Ocean.Count} ocean_sampled_fault={shifted.Ocean.Count} sampling_mask_delta={Diff(control.Ocean,ordinarySampled.Ocean)} fault_mask_delta={Diff(ordinarySampled.Ocean,shifted.Ocean)} temperature_changed={shifted.Tiles.Count(t=>t.TemperatureRaw!=ordinarySampled.Tiles[I(t.Cell)].TemperatureRaw)} surface_changed={shifted.Tiles.Count(t=>t.Surface!=ordinarySampled.Tiles[I(t.Cell)].Surface)} runoff_changed={shifted.Tiles.Count(t=>t.LiquidRunoffRaw!=ordinarySampled.Tiles[I(t.Cell)].LiquidRunoffRaw)} runoff_plain={ordinarySampled.Balance.InputRaw} runoff_fault={shifted.Balance.InputRaw} loss_plain={ordinarySampled.Balance.LossRaw} loss_fault={shifted.Balance.LossRaw} split_land={land} split_open_coast={coast} resolved_coast={resolvedCoast} potential_drops={gate.Drops.Count} max_drop={gate.MaximumDropRaw} local_eligible={gate.LocalEligible} earlier_eligible={earlier.LocalEligible}"));
        var oldRetention=off.Retention;var newRetention=on.Retention;
        foreach(var (geo,retained) in new[]{(control,oldRetention),(shifted,newRetention)})
        {
            Assert.Equal(geo.Balance.InputRaw,retained.Balance.InputRaw);
            Assert.Equal(retained.Balance.InputRaw,retained.Balance.LossRaw+retained.Balance.CoastalRaw);
            foreach(var rows in new[]{retained.Spill,retained.Retained})
            {
                Assert.Equal(rows.Count,rows.Select(r=>r.Cell).Distinct().Count());
                Assert.All(rows,r=>{
                    Assert.False(geo.Ocean.Contains(r.Cell));
                    Assert.True(r.ConnectedCorners<=r.CoveredCorners&&r.CoveredCorners<=r.TotalCorners);
                    if(SuefRetentionTopologyAudit.IsLake(r.Terrain))
                    {
                        Assert.Equal(r.TotalCorners,r.ConnectedCorners);
                        Assert.True(r.DepthSumRaw>=surface.GeometryProfile.MinimumLakeDepthSumRaw);
                    }
                    if(r.Terrain==SuefTerrainKind.Wetland)
                        Assert.True(2*r.ConnectedCorners>=r.TotalCorners);
                });
            }
        }
        var originalLakes=surface.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .Select(g=>g.Previous.Tile.FineStrategicCellId).ToHashSet();
        var controlLakes=oldRetention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).Select(r=>r.Cell).ToHashSet();
        var shiftedLakes=newRetention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).Select(r=>r.Cell).ToHashSet();
        var finalGate=SuefTierDropMaterializationAudit.Read(shifted.Graph,newRetention.Balance,surface.GameplayRiverCutoffRaw!.Value,split);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_TIER_FOOTPRINT seed={seed} model={model} native_lakes={originalLakes.Count} control_lakes={controlLakes.Count} control_lake_delta={Diff(originalLakes,controlLakes)} fault_lakes={shiftedLakes.Count} control_wetlands={oldRetention.Retained.Count(r=>r.Terrain==SuefTerrainKind.Wetland)} fault_wetlands={newRetention.Retained.Count(r=>r.Terrain==SuefTerrainKind.Wetland)} control_partial_bands={oldRetention.Spill.Count(r=>r.ConnectedCorners*2>=r.TotalCorners&&r.ConnectedCorners<r.TotalCorners)} fault_partial_bands={newRetention.Spill.Count(r=>r.ConnectedCorners*2>=r.TotalCorners&&r.ConnectedCorners<r.TotalCorners)} native_loss={surface.Loss.Flow.TotalAppliedLossRaw} control_loss={oldRetention.Balance.LossRaw} fault_whole_loss={shifted.Balance.LossRaw} fault_retention_loss={newRetention.Balance.LossRaw} fault_drops={finalGate.Drops.Count} max_drop={finalGate.MaximumDropRaw} local_eligible={finalGate.LocalEligible}"));
        long local=surface.GameplayRiverCutoffRaw!.Value,tributary=surface.GameplayTributaryCutoffRaw!.Value,
            principal=surface.GameplayMouthCutoffRaw!.Value;
        var oldRivers=off.Rivers;var newRivers=on.Rivers;
        Assert.True(principal>=tributary);
        foreach(var result in new[]{oldRivers,newRivers})
        {
            Assert.All(result.Rivers,r=>{
                Assert.True(r.Edge.HasValue&&r.IsRiver&&r.Flow.Raw>=local);
                Assert.True(result.Mouths[r.Flow.Link].BranchRaw>=tributary);
            });
            Assert.All(result.VerticalWitnesses,r=>Assert.Null(r.Edge));
            Assert.Equal(result.Rivers.Count,result.Rivers.Select(r=>r.Flow.Link).Distinct().Count());
        }
        var nativeRivers=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        var oldIds=oldRivers.Rivers.Select(r=>r.Edge!.Value).ToHashSet();
        var newIds=newRivers.Rivers.Select(r=>r.Edge!.Value).ToHashSet();
        int nativeDelta=nativeRivers.Keys.Except(oldIds).Count()+oldIds.Except(nativeRivers.Keys).Count();
        int flowDelta=oldRivers.Rivers.Count(r=>nativeRivers.TryGetValue(r.Edge!.Value,out long q)&&q!=r.Flow.Raw);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_TIER_RIVERS seed={seed} model={model} native={nativeRivers.Count} disabled={oldIds.Count} disabled_mask_delta={nativeDelta} disabled_flow_delta={flowDelta} fault={newIds.Count} fault_links={newRivers.Rivers.Count} fault_split={newIds.Count(split.Contains)} parallel_edges={newRivers.ParallelPhysicalEdges} vertical_witnesses={newRivers.VerticalWitnesses.Count} connected_lakes={newRivers.ConnectedLakes} same_lake_returns={newRivers.SameLakeReturns}"));
        var oldSoil=off.Soil;var newSoil=on.Soil;
        var refs=config.Rules.Production;
        var oldOutput=SuefTierPrimaryProductionLab.Read(off.Geography,off.Soil,refs);var newOutput=onConsumers.Production;
        var crops=CropCatalog.All.ToDictionary(c=>c.Id,c=>new CommodityId((uint)c.Id+2U));
        var wood=new CommodityId(1U);var stone=new CommodityId(2U);
        var nativeProduction=new SuefPrimaryProduction(prepared,refs,crops,wood,stone);
        int moistureDelta=0,terrainDelta=0,cropDelta=0,woodDelta=0,stoneDelta=0,changedMoisture=0,changedCrop=0,changedWood=0,changedStone=0;
        for(int i=0;i<world.Tiles.Count;i++)
        {
            var id=world.Tiles[i].Id;var s=oldSoil[i];var t=newSoil[i];
            Assert.Equal(field.Tiles[i].ReliefRaw,s.LocalReliefRaw);
            Assert.InRange(s.EffectiveMoistureRaw,control.Tiles[i].MoistureRaw,1_000_000L);
            Assert.InRange(t.EffectiveMoistureRaw,shifted.Tiles[i].MoistureRaw,1_000_000L);
            if(s.EffectiveMoistureRaw!=surface.EffectiveMoistureAt(s.Cell))moistureDelta++;
            if(s.Terrain!=surface.TerrainAt(s.Cell))terrainDelta++;
            if(t.EffectiveMoistureRaw!=s.EffectiveMoistureRaw)changedMoisture++;
            for(int j=0;j<CropCatalog.Count;j++)
            {
                if(oldOutput[i].Crops[j]!=nativeProduction.Quote(id,PhysicalWorkerOccupation.Agriculture,crops[CropCatalog.All[j].Id]).WholeTurnOutput)cropDelta++;
                if(oldOutput[i].Crops[j]!=newOutput[i].Crops[j])changedCrop++;
            }
            if(oldOutput[i].Wood!=nativeProduction.Quote(id,PhysicalWorkerOccupation.Forestry,wood).WholeTurnOutput)woodDelta++;
            if(oldOutput[i].Stone!=nativeProduction.Quote(id,PhysicalWorkerOccupation.Mining,stone).WholeTurnOutput)stoneDelta++;
            if(oldOutput[i].Wood!=newOutput[i].Wood)changedWood++;
            if(oldOutput[i].Stone!=newOutput[i].Stone)changedStone++;
            if(SuefTerrainClassifier.Surface(t.Terrain)!=FoundationFineSurfaceKind.Land)
            {
                Assert.All(newOutput[i].Crops,q=>Assert.Equal(0UL,q));
                Assert.Equal(0UL,newOutput[i].Wood);Assert.Equal(0UL,newOutput[i].Stone);
            }
        }
        foreach(var link in shifted.Graph.Links.Where(l=>l.Edge.HasValue&&split.Contains(l.Edge.Value)))
            Assert.True(link.Bank.HasValue);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_TIER_PRODUCTION seed={seed} model={model} disabled_moisture_delta={moistureDelta} disabled_terrain_delta={terrainDelta} disabled_crop_delta={cropDelta} disabled_wood_delta={woodDelta} disabled_stone_delta={stoneDelta} changed_moisture={changedMoisture} changed_crop_quotes={changedCrop} changed_wood={changedWood} changed_stone={changedStone}"));
        // The disabled control is a strict compatibility gate, not only a log.
        Assert.Equal(0,nativeDelta);Assert.Equal(0,flowDelta);
        Assert.True(originalLakes.SetEquals(controlLakes));
        Assert.Equal(surface.Loss.Flow.TotalAppliedLossRaw,oldRetention.Balance.LossRaw);
        Assert.Equal(0,moistureDelta);Assert.Equal(0,terrainDelta);Assert.Equal(0,cropDelta);
        Assert.Equal(0,woodDelta);Assert.Equal(0,stoneDelta);
        var policy=config.Rules.Logistics;
        var nativeLogistics=new SuefBoundNaturalLogistics(prepared,policy);
        var oldQuotes=SuefRecomposedLogisticsLab.Read(topology,plain,control,oldRetention,off.Rivers,oldSoil,policy,100_000);
        var newQuotes=onConsumers.Logistics;
        Assert.Empty(oldQuotes.UnresolvedCoasts);Assert.Empty(oldQuotes.ParallelRivers);
        bool Ground(FoundationFineSurfaceKind a,FoundationFineSurfaceKind b)=>a==FoundationFineSurfaceKind.Land&&b==FoundationFineSurfaceKind.Land;
        bool Coast(FoundationFineSurfaceKind a,FoundationFineSurfaceKind b)=>
            a==FoundationFineSurfaceKind.Land&&b==FoundationFineSurfaceKind.OpenWater||
            b==FoundationFineSurfaceKind.Land&&a==FoundationFineSurfaceKind.OpenWater;
        int nativeCount=topology.Edges.Count(e=>Ground(surface.SurfaceAt(e.IncidentCellIds[0]),surface.SurfaceAt(e.IncidentCellIds[1]))||
            Coast(surface.SurfaceAt(e.IncidentCellIds[0]),surface.SurfaceAt(e.IncidentCellIds[1])));
        Assert.Equal(nativeCount,oldQuotes.Quotes.Count);
        foreach(var q in oldQuotes.Quotes)
        {
            var eid=new PhysicalTacticalEdgeId(topology.Parameters,q.Edge);
            var row=nativeLogistics.NaturalStock(eid);
            Assert.Equal(row.FreePhysicalCostMicroPerWholeCargoUnit,q.Rate);
            Assert.Equal(row.NaturalConstructionCostMoneyMicro!.Value,q.Capital);
            Assert.Equal(row.CargoMicroAtReferenceLoad,q.Cargo);
            if(q.GroundEffort.HasValue)Assert.Equal(nativeLogistics.PhysicalGroundEffortMicro(eid),q.GroundEffort.Value);
        }
        int expected=topology.Edges.Count(e=>{
            var a=SuefTerrainClassifier.Surface(newSoil[I(e.IncidentCellIds[0])].Terrain);
            var b=SuefTerrainClassifier.Surface(newSoil[I(e.IncidentCellIds[1])].Terrain);
            return Ground(a,b)||Coast(a,b);
        });
        Assert.Equal(expected,newQuotes.Quotes.Count+newQuotes.UnresolvedCoasts.Count+newQuotes.ParallelRivers.Count);
        Assert.Equal(newQuotes.Quotes.Count,newQuotes.Quotes.Select(q=>q.Edge).Distinct().Count());
        var baseline=oldQuotes.Quotes.ToDictionary(q=>q.Edge);
        int changedRate=0,changedCapital=0,changedEffort=0,newEdges=0;
        double maxGround=1,maxCoast=1,maxEffort=1;
        foreach(var q in newQuotes.Quotes)
        {
            Assert.True(q.Rate>0&&q.Capital>0&&q.Cargo>0);
            ulong invested=FoundationInfrastructureCapitalResponse.ProjectUnitCost(q.Rate,q.Capital,q.Capital);
            Assert.True(invested>0&&invested<=q.Rate);
            if(!baseline.TryGetValue(q.Edge,out var prior)){newEdges++;continue;}
            if(q.Rate!=prior.Rate)changedRate++;
            if(q.Capital!=prior.Capital)changedCapital++;
            if(q.GroundEffort!=prior.GroundEffort)changedEffort++;
            if(q.GroundEffort.HasValue&&prior.GroundEffort.HasValue)
            {
                maxGround=Math.Max(maxGround,q.Rate/(double)prior.Rate);
                maxEffort=Math.Max(maxEffort,q.GroundEffort.Value/(double)prior.GroundEffort.Value);
            }
            if(!q.GroundEffort.HasValue&&!prior.GroundEffort.HasValue)maxCoast=Math.Max(maxCoast,q.Rate/(double)prior.Rate);
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_RECOMPOSED_LOGISTICS seed={seed} model={model} native_quotes={nativeCount} disabled_exact={oldQuotes.Quotes.Count} fault_quotes={newQuotes.Quotes.Count} unresolved_coasts={newQuotes.UnresolvedCoasts.Count} parallel_rivers={newQuotes.ParallelRivers.Count} split_rivers={newQuotes.SplitRiverEdges} new_edges={newEdges} changed_rate={changedRate} changed_capital={changedCapital} changed_effort={changedEffort} max_ground_ratio={maxGround:F4} max_effort_ratio={maxEffort:F4} max_coast_ratio={maxCoast:F4}"));
        Assert.Empty(newQuotes.UnresolvedCoasts);
        Assert.Empty(newQuotes.ParallelRivers);
        var oldWater=SuefTierOpenWaterContactLab.Read(topology,plain,control,oldRetention,oldSoil);
        var newWater=SuefTierOpenWaterContactLab.Read(topology,faulted,shifted,newRetention,newSoil);
        var oldWaterIds=oldWater.Select(w=>w.Edge).ToHashSet();
        Assert.True(oldWaterIds.SetEquals(topology.Edges.Where(e=>e.IncidentCellIds.All(c=>
            surface.SurfaceAt(c)==FoundationFineSurfaceKind.OpenWater)).Select(e=>e.Id)));
        Assert.Equal(newWater.Count,newWater.Select(w=>w.Edge).Distinct().Count());
        Console.WriteLine(FormattableString.Invariant(
            $"GA_SHORE_ACCESS seed={seed} model={model} recovered_coasts={newQuotes.RecoveredCoasts} recessed_shore_quotes={newQuotes.RecessedShoreQuotes} unresolved_coasts={newQuotes.UnresolvedCoasts.Count} open_water_edges_control={oldWater.Count} open_water_edges_fault={newWater.Count} control_dry_crest={oldWater.Count(w=>!w.SharedWetContact)} fault_dry_crest={newWater.Count(w=>!w.SharedWetContact)} control_distinct_levels={oldWater.Count(w=>!w.EqualDatum)} fault_distinct_levels={newWater.Count(w=>!w.EqualDatum)} split_water_edges={newWater.Count(w=>w.Split)} split_dry_crest={newWater.Count(w=>w.Split&&!w.SharedWetContact)} split_distinct_levels={newWater.Count(w=>w.Split&&!w.EqualDatum)}"));
        var nativeWater=new SuefPreparedAquaticFreight(surface,policy.SeaRate);
        var oldAquatic=new SuefTierAquaticQuoteLab(topology,plain,control,oldRetention,off.Rivers,oldSoil,policy);
        var newAquatic=onConsumers.Aquatic;
        Assert.Empty(oldAquatic.Unsupported);Assert.Empty(newAquatic.Unsupported);
        Assert.Empty(oldAquatic.DiscontinuousBorders);
        Assert.Equal(oldWater.Count,oldAquatic.WaterBorders.Count);
        foreach(var id in nativeRivers.Keys)
        {
            var native=nativeWater.QuoteNauticalReach(id,policy.RiverReferenceFlow,policy.RiverReferenceCargo);
            var q=oldAquatic.Reaches.GetValueOrDefault(id);
            Assert.Equal(native is null,q is null);
            if(native is null||q is null)continue;
            Assert.Equal(native.FreeRate,q.Rate);Assert.Equal(native.ReferenceCargoMicro,q.Capacity);
            Assert.Equal(native.From,q.FromVertex);Assert.Equal(native.To,q.ToVertex);
        }
        foreach(var bank in oldAquatic.Banks)
        {
            int i=I(bank.Cell);
            Assert.Equal(policy.Operating.Access(world.Tiles[i].TemperatureRaw,surface.EffectiveMoistureAt(bank.Cell),
                field.Boundaries[checked((int)bank.Edge.Value-1)].MinimumSampledApproachRaw(bank.Cell)),bank.Rate);
        }
        int nativeJoins=0,faultJoins=0;
        foreach(var (aquatic,isControl) in new[]{(oldAquatic,true),(newAquatic,false)})
        {
            // Candidate enumeration is local to actual river endpoints.
            var pairs=new HashSet<(FoundationAquaticLocation,FoundationAquaticLocation)>();
            foreach(var r in aquatic.Reaches.Values)
            {
                var a=FoundationAquaticLocation.River(r.Edge);
                foreach(var v in new[]{r.FromVertex,r.ToVertex})
                {
                    var vertex=topology.Vertices[checked((int)v.Value-1)];
                    foreach(var id in vertex.IncidentEdgeIds.Where(id=>id!=r.Edge&&aquatic.Reaches.ContainsKey(id)))
                    {
                        var b=FoundationAquaticLocation.River(id);
                        pairs.Add(a.Ordinal<b.Ordinal?(a,b):(b,a));
                    }
                    foreach(var id in vertex.IncidentCellIds)
                    {
                        var s=(isControl?oldSoil:newSoil)[I(id)];
                        if(SuefTerrainClassifier.Surface(s.Terrain)==FoundationFineSurfaceKind.OpenWater)
                            pairs.Add((a,FoundationAquaticLocation.Sea(id)));
                    }
                }
            }
            foreach(var (a,b) in pairs)
            {
                var q=aquatic.Join(a,b);
                if(isControl)
                {
                    var n=nativeWater.QuoteWaterLink(a,b);
                    Assert.Equal(n is null,q is null);
                    if(n is not null&&q.HasValue)
                    {
                        Assert.Equal(n.AtoBHalfMicro,q.Value.DownstreamUnitCostMicro);
                        Assert.Equal(n.BtoAHalfMicro,q.Value.UpstreamUnitCostMicro);
                    }
                }
                if(q.HasValue){if(isControl)nativeJoins++;else faultJoins++;}
            }
        }
        foreach(var e in newAquatic.DiscontinuousBorders)
        {
            var cells=topology.Edges[checked((int)e.Value-1)].IncidentCellIds;
            Assert.Null(newAquatic.Join(FoundationAquaticLocation.Sea(cells[0]),FoundationAquaticLocation.Sea(cells[1])));
        }
        Console.WriteLine(FormattableString.Invariant(
            $"GA_TIER_AQUATIC seed={seed} model={model} native_reaches={oldAquatic.Reaches.Count} fault_reaches={newAquatic.Reaches.Count} native_banks={oldAquatic.Banks.Count} fault_banks={newAquatic.Banks.Count} native_river_joins={nativeJoins} fault_river_joins={faultJoins} fault_water_borders={newAquatic.WaterBorders.Count} discontinuous_borders={newAquatic.DiscontinuousBorders.Count} unsupported={newAquatic.Unsupported.Count}"));
        // The real native founder placement now shares its core with
        // the opt-in candidate. Compare complete worker records, not
        // merely positive output or a detached list of possible starts.
        var rules=config.Rules;
        foreach(bool foodOnly in new[]{false,true})
        {
            ulong minimum=foodOnly?rules.FounderMinimumCropOutputMicro:0UL;
            var nativeFounders=SuefNewGame.PlaceFounders(prepared,nativeProduction,config.Roster,foodOnly,minimum);
            var disabledFounders=SuefNewGame.PlaceFaultFounders(offConsumers,config.Roster,foodOnly,minimum);
            var faultFounders=SuefNewGame.PlaceFaultFounders(onConsumers,config.Roster,foodOnly,minimum);
            disabledFounders.Require(offConsumers);faultFounders.Require(onConsumers);
            Assert.Throws<InvalidOperationException>(()=>faultFounders.Require(offConsumers));
            // Disabling faults preserves geography, not the superseded economic slope law.
            Assert.Equal(nativeFounders.Workers.Count,disabledFounders.Workers.Count);
            Assert.All(disabledFounders.Workers,w=>Assert.Equal(FoundationFineSurfaceKind.Land,
                off.SurfaceAt(w.TacticalTileId!.Value.FineStrategicCellId)));
            Assert.True(disabledFounders.Workers.SequenceEqual(SuefNewGame.PlaceFaultFounders(offConsumers,config.Roster,foodOnly,minimum).Workers));
            Assert.Equal(nativeFounders.Workers.Count,faultFounders.Workers.Count);
            Assert.Equal(faultFounders.Workers.Count,faultFounders.Workers.Select(w=>w.TacticalTileId).Distinct().Count());
            foreach(var w in faultFounders.Workers)
            {
                var id=w.TacticalTileId!.Value.FineStrategicCellId;
                Assert.Equal(FoundationFineSurfaceKind.Land,on.SurfaceAt(id));
                Assert.Contains(topology.Cells[I(id)].AdjacentCellIds,n=>on.SurfaceAt(n)==FoundationFineSurfaceKind.Land);
                Assert.Contains(id,prepared.Boards[w.CellId]);
                var q=onConsumers.Production[I(id)];
                ulong founderOutput=w.Occupation switch
                {
                    PhysicalWorkerOccupation.Agriculture=>q.Crops[Array.FindIndex(CropCatalog.All.ToArray(),c=>(uint)c.Id+2U==w.Commodity.Value)],
                    PhysicalWorkerOccupation.Forestry=>q.Wood,
                    PhysicalWorkerOccupation.Mining=>q.Stone,
                    _=>throw new InvalidOperationException("Unsupported founder occupation.")
                };
                Assert.Equal(founderOutput,w.OutputMicroPerTurn);
                Assert.True(founderOutput>0&&founderOutput>=minimum);
                if(foodOnly)Assert.Equal(PhysicalWorkerOccupation.Agriculture,w.Occupation);
            }
            var repeated=SuefNewGame.PlaceFaultFounders(onConsumers,config.Roster,foodOnly,minimum);
            Assert.True(repeated.Workers.SequenceEqual(faultFounders.Workers));
            Console.WriteLine(FormattableString.Invariant(
                $"GA_FAULT_FOUNDERS seed={seed} model={model} food_only={foodOnly} count={faultFounders.Workers.Count} changed_sites={nativeFounders.Workers.Zip(faultFounders.Workers,(a,b)=>a.TacticalTileId!=b.TacticalTileId).Count(x=>x)} disabled_geography_exact=true"));
        }
        // Opt-in weighted placement uses the real native/recomposed quote
        // paths and retains canonical worker records and region incidence.
        if(model==SuefPlanetMorphologyLab.Model.CurrentParent)
        {
            var profile=new SuefFounderDistributionProfile(125,0);
            ulong minimum=rules.FounderMinimumCropOutputMicro;
            var native=SuefNewGame.PlaceFounders(prepared,nativeProduction,config.Roster,true,minimum,profile);
            var weighted=SuefNewGame.PlaceFaultFounders(onConsumers,config.Roster,true,minimum,profile);
            weighted.Require(onConsumers);
            Assert.Equal(native.Workers.Count,weighted.Workers.Count);
            Assert.Equal(weighted.Workers.Count,weighted.Workers.Select(w=>w.TacticalTileId).Distinct().Count());
            foreach(var w in weighted.Workers)
            {
                var id=w.TacticalTileId!.Value.FineStrategicCellId;
                Assert.Equal(FoundationFineSurfaceKind.Land,on.SurfaceAt(id));
                Assert.Contains(id,prepared.Boards[w.CellId]);
                Assert.Equal(PhysicalWorkerOccupation.Agriculture,w.Occupation);
                Assert.True(w.OutputMicroPerTurn>0&&w.OutputMicroPerTurn>=minimum);
                Assert.Equal(onConsumers.Production[I(id)].Crops[Array.FindIndex(CropCatalog.All.ToArray(),c=>(uint)c.Id+2U==w.Commodity.Value)],w.OutputMicroPerTurn);
            }
            Assert.True(weighted.Workers.SequenceEqual(SuefNewGame.PlaceFaultFounders(onConsumers,config.Roster,true,minimum,profile).Workers));
            var opening=SuefNewGame.ComposeFaultGenesis(onConsumers,weighted,config.Roster,rules.Nutrition,mandatoryWarRing:true);
            var exploration=SuefNewGame.ComposeFaultExploration(onConsumers,weighted,config.Roster,rules.Nutrition,mandatoryWarRing:true);
            var hasher=new GlobalArena.Simulation.CanonicalWorldStateHasher();
            Assert.Equal(hasher.Compute(opening),hasher.Compute(exploration.Genesis));
            Assert.Equal(config.Roster.Civilizations.Count,opening.Diplomacy.Relations.Count);
            // This is a real bound living founder, not an extinct identity.
            Assert.Throws<InvalidOperationException>(()=>opening.ApplyVerifiedCivilizationEliminations(
                new[]{config.Roster.Civilizations[0]}));
            Assert.Empty(opening.Diplomacy.EliminatedCivilizations);
            Assert.Equal(opening.Diplomacy.MandatoryWarRing.ToArray(),opening.Diplomacy.ActiveWarRing.ToArray());
            Assert.Equal(config.Roster.Civilizations.OrderBy(c=>c.Value).ToArray(),
                opening.Diplomacy.MandatoryWarRing.OrderBy(c=>c.Value).ToArray());
            Assert.All(opening.Diplomacy.Relations,r=>Assert.True(opening.Diplomacy.IsMandatoryWar(r.First,r.Second)));
            var fork=exploration.Fork();
            Assert.Equal(hasher.Compute(exploration.Genesis),hasher.Compute(fork.Genesis));
            Assert.Equal(hasher.Compute(exploration.Current),hasher.Compute(fork.Current));
            var oldOpening=SuefNewGame.ComposeFaultGenesis(onConsumers,weighted,config.Roster,rules.Nutrition);
            Assert.Empty(oldOpening.Diplomacy.MandatoryWarRing);
            Assert.Empty(oldOpening.Diplomacy.Relations);
            Assert.NotEqual(hasher.Compute(oldOpening),hasher.Compute(opening));
        }
        SuefFounderDistributionCalibration.Read(seed,model,onConsumers,rules.FounderMinimumCropOutputMicro);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
    }
}
