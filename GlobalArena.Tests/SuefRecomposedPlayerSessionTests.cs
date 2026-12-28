using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedPlayerSessionTests
{
    [Fact]
    public void HumanProjectionAndSubmissionUseOnlyAcceptedRecomposedState()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World,SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var none=Array.Empty<SuefFounderStep>();
        var opening=SuefRecomposedFirstPublication.Publish(source,none,config.Rules.Time,provider,
            config.Rules.Settlement,config.Rules.Cycle);
        var owner=config.Human;
        var policy=new SuefRecomposedCollectiveDiscoveryRequest(config.Roster.Civilizations.Where(o=>o!=owner)
            .Select(o=>new SuefRecomposedDiscoveryRequest(o,2,0,BigInteger.Pow(10,100),
                SuefTileFinalistObjective.CashAndSurvivingCapital,4,EnableMigration:false,
                EnableGrowth:false,EnableConversion:true)).ToArray(),4);
        var host=new SuefRecomposedCivilianHost(opening,owner,policy);
        var player=new SuefRecomposedPlayerSession(host);
        var read=player.Read();
        Assert.Same(read,player.Read());
        Assert.Equal(opening.Hash,read.OpeningHash);
        Assert.Equal(owner,read.Snapshot.Owner);
        Assert.Equal(opening.State.Revision,read.Snapshot.Turn);
        Assert.Equal(opening.State.Treasury.Get(owner).CashScaled,read.Snapshot.CashScaled);
        var human=opening.State.Workers.Workers.Single(w=>w.Owner==owner);
        var foreign=opening.State.Workers.Workers.First(w=>w.Owner!=owner);
        Assert.Equal(human.Id,Assert.Single(read.Snapshot.Workers).Worker);
        Assert.Equal(SuefPersonalNameAssignment.Workers(opening.State,world)[human.Id].DisplayName,
            Assert.Single(read.Snapshot.Workers).DisplayName);
        Assert.All(read.Snapshot.Tiles,t=>Assert.Null(t.ProvinceName));
        Assert.Empty(read.Snapshot.OwnCapital);
        Assert.Empty(read.Snapshot.OwnElectricalProjects);
        Assert.Empty(read.Snapshot.OwnIndustrialProjects);
        var visibility=SuefVisibilitySnapshot.BuildRecomposed(opening,world).For(owner);
        var known=opening.Fork().Knowledge(owner).KnownTiles.ToHashSet();
        Assert.Null(player.ElectricalSite(foreign.Id));
        var energy=Assert.IsType<SuefPlayerElectricalSite>(player.ElectricalSite(human.Id));
        var energyNode=human.TacticalTileId!.Value;
        Assert.Equal(world.NaturalEnergy.At(energyNode),energy.Natural);
        var expectedRivers=world.Topology.Cells[checked((int)energyNode.FineStrategicCellId.Value-1)].IncidentEdgeIds
            .Where(id=>world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds
                .All(c=>known.Contains(new PhysicalTacticalTileId(world.Topology.Parameters,c))))
            .Select(id=>world.NaturalEnergy.RiverAt(new PhysicalTacticalEdgeId(world.Topology.Parameters,id)))
            .Where(r=>r.HasValue).Select(r=>r!.Value)
            .OrderByDescending(r=>r.PotentialMicro).ThenBy(r=>r.Edge.Value).ToArray();
        Assert.Equal(expectedRivers,energy.KnownRivers.ToArray());
        Assert.Same(opening,host.Current);
        Assert.Same(read,player.Read());
        Assert.Equal(known.Concat(visibility.UnitVisible).Concat(visibility.CommercialVisible)
            .Distinct().OrderBy(t=>t.FineStrategicCellId.Value).ToArray(),
            read.Snapshot.Tiles.Select(t=>t.Tile).ToArray());
        Assert.All(read.Snapshot.Tiles,t=>
        {
            Assert.Equal(world.Soil[checked((int)t.Tile.FineStrategicCellId.Value-1)].Terrain,t.Terrain);
            Assert.Equal(known.Contains(t.Tile),t.KnownByScouts);
            if(t.Tile!=human.TacticalTileId)Assert.Null(t.LocalMinerals);
        });
        Assert.True(read.Snapshot.Tiles.Count<world.Topology.Cells.Count);
        var map=player.Map(1);
        Assert.Same(map,player.Map(1));
        Assert.False(map.GeographyReview);Assert.Null(map.FaultReview);
        Assert.Equal(read.Snapshot.Tiles.Select(t=>t.Tile).ToArray(),map.Tiles.Select(t=>t.State.Tile).ToArray());
        var disclosed=map.Tiles.Select(t=>t.State.Tile.FineStrategicCellId).ToHashSet();
        Assert.All(map.PhysicalVertices,v=>Assert.Null(v.RelativeElevationRaw));
        Assert.Equal(map.Tiles.SelectMany(t=>t.Boundary).Distinct().OrderBy(v=>v.Value).ToArray(),
            map.PhysicalVertices.Select(v=>v.Id).ToArray());
        foreach(var tile in map.Tiles)
        {
            var id=tile.State.Tile.FineStrategicCellId;
            Assert.Equal(world.Relief.Center(id)-world.Geography.SeaLevelRaw,tile.RelativeElevationRaw);
            Assert.Equal(world.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.Count,tile.ReliefBanks.Count);
            foreach(var bank in tile.ReliefBanks)
            {
                var edge=world.Topology.Edges[checked((int)bank.Edge.FineStrategicEdgeId.Value-1)];
                Assert.Contains(id,edge.IncidentCellIds);
                Assert.Equal(edge.IncidentVertexIds[0],bank.From);Assert.Equal(edge.IncidentVertexIds[1],bank.To);
                for(int i=0;i<5;i++)
                    Assert.Equal(world.Relief.Bank(edge.Id,id).At(i)-world.Geography.SeaLevelRaw,bank.RelativeHeight.At(i));
            }
        }
        foreach(var river in map.Rivers)
        {
            var reach=world.Rivers.Rivers.Single(r=>r.Edge==river.Edge.FineStrategicEdgeId);
            Assert.Equal(reach.Flow.Raw,river.FlowRaw);Assert.Equal(reach.Role,river.Role);
            Assert.Equal(world.Geography.Graph.Links[reach.Flow.Link].Bank,river.Bank);
            Assert.All(world.Topology.Edges[checked((int)river.Edge.FineStrategicEdgeId.Value-1)].IncidentCellIds,
                id=>Assert.Contains(id,disclosed));
        }
        var cartography=new SuefPlayerCartography(world);
        var terminalBook=SuefRiverMouthApproach.ReadTerminals(world).Contacts
            .Where(t=>t.Approach.RequiresContinuation).ToDictionary(t=>t.Edge);
        foreach(var river in map.Rivers)
        {
            if(terminalBook.TryGetValue(river.Edge.FineStrategicEdgeId,out var t)&&disclosed.Contains(t.Water))
                Assert.Equal(new SuefMapMouth(t.Water,t.Approach.ShoreFraction!.Value),river.Mouth);
            else Assert.Null(river.Mouth);
        }
        // Real prepared terminal, detached disclosure witness; no scout
        // state change. All three cells are required before projection.
        var terminal=terminalBook.Values.First();
        var reachRow=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        var mouthRiver=new SuefMapRiver(new(world.Topology.Parameters,terminal.Edge),
            world.Geography.Graph.Nodes[reachRow.Flow.From].Vertex,terminal.Vertex,
            reachRow.Flow.Raw,reachRow.Role){Bank=world.Geography.Graph.Links[terminal.Link].Bank};
        var banksKnown=world.Topology.Edges[checked((int)terminal.Edge.Value-1)].IncidentCellIds.ToHashSet();
        Assert.DoesNotContain(terminal.Water,banksKnown);
        Assert.Null(cartography.ProjectMouth(mouthRiver,banksKnown).Mouth);
        var allKnown=banksKnown.Append(terminal.Water).ToHashSet();
        var projected=cartography.ProjectMouth(mouthRiver,allKnown);
        Assert.Equal(new SuefMapMouth(terminal.Water,terminal.Approach.ShoreFraction!.Value),projected.Mouth);
        foreach(var hidden in allKnown)
            Assert.Null(cartography.ProjectMouth(projected,allKnown.Where(t=>t!=hidden).ToHashSet()).Mouth);
        Assert.Equal(projected,cartography.ProjectMouth(mouthRiver,allKnown));
        Console.WriteLine($"GA_MOUTH_DISCLOSURE edge={terminal.Edge.Value} water={terminal.Water.Value} all_three=true each_hidden=false");
        Assert.Throws<InvalidOperationException>(()=>cartography.ReviewGeography(map,1));
        var scoped=new SuefScopedRelief(map);
        Assert.Equal(disclosed.OrderBy(x=>x.Value).ToArray(),scoped.Tiles.Keys.OrderBy(x=>x.Value).ToArray());
        foreach(var edge in scoped.Edges)
        {
            var incident=world.Topology.Edges[checked((int)edge.Key.Value-1)].IncidentCellIds;
            Assert.Equal(incident.Where(disclosed.Contains).OrderBy(c=>c.Value).ToArray(),scoped.Incident(edge.Key));
            if(edge.Value.Length==1)Assert.False(scoped.Walls.ContainsKey(edge.Key));
        }
        // Explicit detached geometry witness, not a grant of player vision.
        // Choose an actual split edge and disclose just its two real banks.
        var split=world.Relief.SplitEdges.First();
        var actualEdge=world.Topology.Edges[checked((int)split.Value-1)];
        var witnessTiles=actualEdge.IncidentCellIds.Select(id=>
        {
            var cell=world.Geometry.GetCell(id);
            var banks=world.Topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds.Select(eid=>
            {
                var e=world.Topology.Edges[checked((int)eid.Value-1)];
                var b=world.Relief.Bank(eid,id);long sea=world.Geography.SeaLevelRaw;
                return new SuefMapReliefBank(new(world.Topology.Parameters,eid),e.IncidentVertexIds[0],e.IncidentVertexIds[1],
                    new(b.At(0)-sea,b.At(1)-sea,b.At(2)-sea,b.At(3)-sea,b.At(4)-sea));
            }).ToArray();
            return new SuefMapTile(new(new(world.Topology.Parameters,id),world.Soil[checked((int)id.Value-1)].Terrain,true,true,false),
                cell.Center,cell.BoundaryVertexIds,Array.Empty<StrategicCellId>()){ReliefBanks=banks,
                RelativeElevationRaw=world.Relief.Center(id)-world.Geography.SeaLevelRaw};
        }).ToArray();
        var witness=map with {Tiles=witnessTiles,PhysicalVertices=witnessTiles.SelectMany(t=>t.Boundary).Distinct()
            .Select(v=>new SuefMapVertex(v,world.Geometry.GetVertex(v).Position)).ToArray()};
        var pair=new SuefScopedRelief(witness);
        var wall=Assert.Single(pair.Walls);
        Assert.Equal(split,wall.Key);Assert.NotEmpty(wall.Value.Triangles);
        Assert.All(wall.Value.Triangles,t=>Assert.True(t.TwiceParametricArea>0));
        Assert.Empty(new SuefScopedRelief(witness with {Tiles=witnessTiles.Take(1).ToArray()}).Walls);
        Console.WriteLine($"GA_FAULT_SCOPED_RELIEF disclosed={disclosed.Count} witness_walls={pair.Walls.Count} faces={wall.Value.Triangles.Count}");


        Assert.Equal(provider.PurchasedGrowth!.QuoteBatchWithinBudget(opening.State.PurchasedDemography.Get(owner),
            1UL,BigInteger.Max(BigInteger.Zero,read.Snapshot.CashScaled)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro),
            read.NextWorkerPriceMoneyMicro);
        Assert.Empty(player.MoveChoices(foreign.Id));
        Assert.Empty(player.ConversionChoices(foreign.Id));
        foreach(var target in player.MoveChoices(human.Id))
            Assert.True(opening.Fork().RequireKnownTimedEdge(new(owner,human.Id,human.TacticalTileId!.Value,target)).IsValid);
        Assert.Throws<ArgumentException>(()=>player.Submit(read.OpeningHash,
            new[]{new SuefFounderStep(owner,foreign.Id,foreign.TacticalTileId!.Value,foreign.TacticalTileId!.Value)}));
        Assert.Same(read,player.Read());
        // Independent hybrid branch, no native sales used as inputs.
        var hybrid=SuefProvinceStationaryPublication.Publish(source,config.Rules.Time,provider,
            config.Rules.Settlement,config.Rules.Cycle with {ExactCivilianMarket=true},4096,hybridRegional:true);
        var hybridPlayer=new SuefProvincePlayerSession(hybrid,owner);
        Assert.Equal(player.ConversionChoices(human.Id).ToArray(),hybridPlayer.ConversionChoices(human.Id).ToArray());
        Assert.Empty(hybridPlayer.ConversionChoices(foreign.Id));
        var hybridChoice=hybridPlayer.ConversionChoices(human.Id).First();
        var hybridOrders=hybrid.PrepareCollectiveConversion(owner,hybridChoice);
        var expectedHybrid=hybrid.Advance(occupationOrders:hybridOrders);
        var hybridRead=hybridPlayer.Submit(hybrid.Hash,none,conversion:hybridChoice);
        Assert.Equal(expectedHybrid.Hash,hybridRead.OpeningHash);
        Assert.Equal(hybridChoice.Commodity,Assert.Single(hybridRead.Snapshot.Workers).Commodity);
        Assert.Equal(expectedHybrid.Advance().Hash,hybridPlayer.Submit(expectedHybrid.Hash,none).OpeningHash);
        Console.WriteLine("GA_PROVINCE_PLAYER03_HYBRID conversion=true continuation=true native_choices=true");
        var conversion=player.ConversionChoices(human.Id).First();
        var orders=opening.PrepareCollectiveConversion(owner,conversion);
        var next=player.Submit(read.OpeningHash,none,conversion:conversion);
        Assert.Equal(opening.Advance(none,occupationOrders:orders).Hash,next.OpeningHash);
        Assert.Equal(conversion.Commodity,Assert.Single(next.Snapshot.Workers).Commodity);
        Assert.Equal(Assert.Single(read.Snapshot.Workers).DisplayName,Assert.Single(next.Snapshot.Workers).DisplayName);
        Assert.Equal(read.Snapshot.Turn+1UL,next.Snapshot.Turn);
        Assert.NotSame(map,player.Map(1));
        Assert.Equal(next.Snapshot.Turn,player.Map(1).Turn);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(read.OpeningHash,none));
        Assert.Same(next,player.Read());
        var prior=host.Current;
        var after=player.Submit(next.OpeningHash,none);
        Assert.Equal(prior.AdvanceWithCollectiveDiscovery(policy,none).Publication.Hash,after.OpeningHash);
        Assert.Equal(next.Snapshot.Turn+1UL,after.Snapshot.Turn);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_PLAYER revision={after.Snapshot.Turn} disclosed={after.Snapshot.Tiles.Count} workers={after.Snapshot.Workers.Count}");
    }

    [Theory]
    [InlineData(0,0,0,0,true)]
    [InlineData(0,0,20,20,false)]
    [InlineData(0,20,20,0,false)]
    [InlineData(0,15,15,0,true)]
    [InlineData(10,10,0,0,false)]
    public void LakeFringeRequiresPositiveSharedBankOverlap(long a0,long a1,long b0,long b1,bool expected)
        =>Assert.Equal(expected,SuefScopedRelief.WetBankOverlap(10d,a0,a1,b0,b1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalibratedShorelineStartupUsesAcceptedCivilianHostAndPlayerOrders(bool regionalRoughness)
    {
        // Same startup path as the Godot civilian preview, including
        // real founders, maintenance, growth and collective discovery.
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        const int budget=12;
        var requests=config.Roster.Civilizations.Where(o=>o!=config.Human)
            .Select(o=>new SuefRecomposedDiscoveryRequest(o,2,0,0,SuefTileFinalistObjective.CashAndSurvivingCapital,
                budget,ProductiveInvestmentMoneyMicro:100_000UL,LogisticsInvestmentMoneyMicro:100_000UL,
                EnableConversion:true)).ToArray();
        var host=config.StartRecomposedCivilian(SuefPlanetMorphologyLab.Model.CurrentParent,true,100_000,
            new(requests,budget),calibratedShoreline:true,regionalRoughness:regionalRoughness);
        var player=new SuefRecomposedPlayerSession(host);
        var none=Array.Empty<SuefFounderStep>();
        void Check(ulong turn)
        {
            var current=host.Current;
            Assert.Equal(turn,current.State.Revision);
            Assert.True(current.Close.Economic.Policy.ExactCivilianMarket);
            Assert.True(current.Close.Economic.Policy.ExperimentalShorelineMarket);
            Assert.True(current.Close.Economic.History.ShorelineResources);
            Assert.NotNull(current.Maintenance);
            Assert.NotNull(current.Nutrition);
            var market=current.Close.Economic.Result.Market;
            Assert.Equal(current.Close.Physical.Calendar.TotalProductionMicro,market.SoldGoodsMicro);
            Assert.Equal(market.GrossScaled,market.FreightScaled+market.TreasuryCreditScaled);
            Assert.Equal(current.Hash,player.Read().OpeningHash);
            Assert.Equal(turn,player.Map(1).Turn);
            Assert.False(player.Map(1).GeographyReview);
            Assert.Null(player.Map(1).FaultReview);
            Console.WriteLine($"GA_SHORELINE_PLAYER turn={turn} workers={current.State.Workers.Workers.Count} production={market.SoldGoodsMicro} remote={market.RemoteGoodsMicro} treasury={market.TreasuryCreditScaled} disclosed={player.Read().Snapshot.Tiles.Count} exact=true shoreline=true roughness={regionalRoughness}");
        }
        Check(1UL);
        var before=player.Read();
        var worker=Assert.Single(before.Snapshot.Workers);
        var normal=player.Map(1);
        var moves=player.MoveChoices(worker.Worker).ToArray();
        var construction=player.ConstructionChoices(worker.Worker).ToArray();
        var known=normal.Tiles.Select(t=>t.State.Tile).ToHashSet();
        var review=player.ReviewGeography(1);
        Assert.True(review.GeographyReview);
        Assert.Null(review.FaultReview);
        Assert.Equal(review.Physical.StrategicCellCount,(ulong)review.Tiles.Count);
        Assert.All(review.Tiles,t=>Assert.NotEmpty(t.ReliefBanks));
        Assert.All(review.Tiles.Where(t=>!known.Contains(t.State.Tile)),t=>{
            Assert.False(t.State.KnownByScouts);
            Assert.False(t.State.UnitVisible);
            Assert.False(t.State.CommercialVisible);
            Assert.Null(t.State.LocalMinerals);
        });
        Assert.Contains(review.Rivers,r=>r.Mouth is not null);
        var ice=new StrategicCellId(20822);
        var land=new StrategicCellId(20823);
        var edge=new StrategicEdgeId(62741);
        var scoped=new SuefScopedRelief(review);
        var iceRow=scoped.Tiles[ice];var landRow=scoped.Tiles[land];
        Assert.Equal(SuefTerrainKind.FrozenWater,iceRow.State.Terrain);
        Assert.True(iceRow.RetainedLake);
        Assert.Equal(SuefTerrainKind.FrozenMountain,landRow.State.Terrain);
        Assert.Null(landRow.RelativeWaterLevelRaw);
        for(int q=0;q<4;q++)
        {
            var stage=scoped.LakeFringe[new(land,edge,q)];
            Assert.True(stage.Frozen);
            Assert.Equal(iceRow.RetainedBasin!.Value,stage.Basin);
            Assert.Equal(iceRow.RelativeWaterLevelRaw!.Value,stage.LevelRaw);
        }
        Assert.True(landRow.RelativeElevationRaw!.Value>iceRow.RelativeWaterLevelRaw!.Value);
        Assert.All(scoped.LakeFringe,p=>{
            Assert.Equal(FoundationFineSurfaceKind.Land,SuefTerrainClassifier.Surface(scoped.Tiles[p.Key.Cell].State.Terrain));
            Assert.True(scoped.Tiles[p.Value.Source].RetainedLake);
            Assert.Equal(scoped.Tiles[p.Value.Source].RelativeWaterLevelRaw!.Value,p.Value.LevelRaw);
            Assert.Equal(scoped.Tiles[p.Value.Source].RetainedBasin!.Value,p.Value.Basin);
            var own=scoped.Bank(p.Key.Cell,p.Key.Edge);
            Assert.True(own.FromBasin==p.Value.Basin||own.ToBasin==p.Value.Basin);
            if(own.FromBasin==own.ToBasin)Assert.Equal(own.FromBasin,p.Value.Basin);
        });
        // A retained water source must be disclosed; a land-only subset
        // cannot infer an unseen lake or its level.
        var landOnly=review with {Tiles=Array.AsReadOnly(new[]{landRow})};
        Assert.Empty(new SuefScopedRelief(landOnly).LakeFringe);
        var two=review with {Tiles=Array.AsReadOnly(new[]{iceRow,landRow})};
        var localFringe=new SuefScopedRelief(two).LakeFringe;
        Assert.All(Enumerable.Range(0,4),q=>Assert.True(localFringe.ContainsKey(new(land,edge,q))));
        // Same physical elevations, but no common hydraulic basin:
        // sub-stage geometry alone must never admit the upstream stage.
        var foreignLand=landRow with {ReliefBanks=Array.AsReadOnly(landRow.ReliefBanks
            .Select(b=>b with {FromBasin=null,ToBasin=null}).ToArray())};
        var foreign=two with {Tiles=Array.AsReadOnly(new[]{iceRow,foreignLand})};
        Assert.Empty(new SuefScopedRelief(foreign).LakeFringe);
        Console.WriteLine($"GA_LAKE_FRINGE roughness={regionalRoughness} faces={scoped.LakeFringe.Count} land_cells={scoped.LakeFringe.Keys.Select(k=>k.Cell).Distinct().Count()} target_faces={scoped.LakeFringe.Keys.Count(k=>k.Cell==land)} stage={iceRow.RelativeWaterLevelRaw} scoped=true");
        Assert.Equal(normal.ProductiveAssets.ToArray(),review.ProductiveAssets.ToArray());
        Assert.Equal(normal.EdgeAssets.ToArray(),review.EdgeAssets.ToArray());
        Assert.Equal(normal.TradeSegments.ToArray(),review.TradeSegments.ToArray());
        Assert.Same(normal,player.Map(1));
        Assert.Same(before,player.Read());
        Assert.Equal(moves,player.MoveChoices(worker.Worker).ToArray());
        Assert.Equal(construction,player.ConstructionChoices(worker.Worker).ToArray());
        Assert.Equal(before.OpeningHash,host.Current.Hash);
        Console.WriteLine($"GA_SHORELINE_PLAYER_REVIEW full={review.Tiles.Count} known={normal.Tiles.Count} mouths={review.Rivers.Count(r=>r.Mouth is not null)} authority=true");
        var conversion=player.ConversionChoices(worker.Worker).First();
        var next=player.Submit(before.OpeningHash,none,conversion:conversion);
        Assert.Equal(conversion.Commodity,Assert.Single(next.Snapshot.Workers).Commodity);
        Check(2UL);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(before.OpeningHash,none));
        Assert.Same(next,player.Read());
        player.Submit(next.OpeningHash,none);
        Check(3UL);
    }
}
