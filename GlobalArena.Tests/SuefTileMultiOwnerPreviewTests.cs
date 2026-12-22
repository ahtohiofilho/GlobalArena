using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileMultiOwnerPreviewTests
{
    [Fact]
    public void CollectiveConversionUsesSellerSpecificPathsAndSeparateOwnerResults()
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=first.Owner;var node=first.TacticalTileId!.Value;
        var multi=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,2);
        var foreign=multi.Roster.Civilizations.Single(o=>o!=owner);
        var surface=geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        var second=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+1UL),owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,node,first.Occupation);
        WorldState.SuefGenesisExploration? genesis=null;
        PhysicalTacticalTileId source=default;
        var candidates=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .SelectMany(tile=>primary.Crops.Values.Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL).OrderByDescending(c=>c.Output)
            .ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value);
        foreach(var c in candidates)
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(c.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var supplier=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+2UL),foreign,region,c.Item,c.Output,
                PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,c.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,multi.Roster,
                new PhysicalWorkerRuntimeState(new[]{first,second,supplier},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(e=>
                (e.A==node&&e.B==c.Tile)||(e.B==node&&e.A==c.Tile)))continue;
            genesis=proposed;source=c.Tile;break;
        }
        Assert.NotNull(genesis);
        // Established low-freight diagnostic fixture, not a gameplay calibration.
        var logistics=rules.Logistics with {Operating=rules.Logistics.Operating with {
            LandBaseMicro=1_000UL,ReliefMicro=0UL,ClimateMicro=0UL,DrainageMicro=0UL}};
        var provider=new SuefBoundNaturalLogistics(geography,logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis!,multi.Rules.Time,provider,multi.Rules.Settlement,multi.Rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        session.Advance(commands);
        var opening=session.Current;
        var paths=session.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        Assert.Equal(2L,paths.PairCount);
        Assert.Contains((foreign,source),paths.Origins);
        Assert.Contains(source,paths.Nodes);
        Assert.Throws<InvalidOperationException>(()=>session.PreviewTileMultiOwnerNetwork(paths,owner,node,first.Id,100,1L));
        var read=session.PreviewTileMultiOwnerNetwork(paths,owner,node,first.Id,100,1000L);
        Assert.InRange(read.BuyerChecks,1L,read.BuyerCheckBound);
        Assert.True(read.QuoteCount<=100);
        var change=read.Options.First(o=>o.Choice!.Item!=first.Commodity&&o.Choice.Occupation==PhysicalWorkerOccupation.Agriculture);
        Assert.Equal(2,change.Choice!.Orders.Count);
        Assert.All(change.Choice.Orders,o=>Assert.Equal(owner,o.Owner));
        Assert.Contains(read.Baseline.Goods.SelectMany(g=>g.Shipments),l=>l.Seller!=l.Buyer);
        foreach(var market in read.Baseline.Goods.Where(g=>g.Item!=first.Commodity&&g.Item!=change.Choice.Item))
            Assert.Same(market,change.Goods.Single(g=>g.Item==market.Item));
        foreach(var arm in new[]{read.Baseline,change})
        {
            var fork=session.ForkForDiagnostics();
            var close=fork.Advance(commands,occupationOrders:arm.Choice?.Orders);
            foreach(var good in arm.Goods)
            {
                foreach(var market in good.Receipts)
                {
                    ulong received=close.Witness.Lines.Where(l=>l.BuyerTile==market.Input.Node&&
                        l.Buyer==market.Input.Owner&&l.Commodity==good.Item)
                        .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
                    Assert.Equal(market.ReceivedMicro,received);
                }
                foreach(var lot in close.Witness.Supply.Where(l=>l.Commodity==good.Item))
                    Assert.Equal(lot.CapacityMicroPerTurn,good.Shipments.Where(l=>l.Source==lot.Tile&&l.Seller==lot.Owner)
                        .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)));
            }
            foreach(var finance in close.Sustainability!.Finances)
                Assert.Equal(arm.Result(finance.Owner),finance.OperatingResultScaled);
            Assert.Equal(opening.Workers.Workers.Single(w=>w.Owner==foreign).Commodity,
                close.State.Workers.Workers.Single(w=>w.Owner==foreign).Commodity);
        }
        Assert.Throws<InvalidOperationException>(()=>session.PreviewTileNutritionHorizon(paths,owner,node,first.Id,1,1000L));
        Assert.Throws<InvalidOperationException>(()=>session.PreviewTileNutritionHorizon(paths,owner,node,first.Id,100,1L));
        var horizon=session.PreviewTileNutritionHorizon(paths,owner,node,first.Id,100,1000L);
        Assert.True(horizon.QuoteCount<=100);
        Assert.InRange(horizon.BuyerChecks,1L,horizon.BuyerCheckBound);
        var nutrition=opening.HumanEfficiency!;
        var horizonChange=Assert.Single(horizon.Options,o=>o.First.Choice!.Item==change.Choice!.Item);
        foreach(var arm in new[]{horizon.Baseline,horizonChange})
        {
            var fork=session.ForkForDiagnostics();
            var one=fork.Advance(commands,occupationOrders:arm.First.Choice?.Orders);
            var actualH=one.ReadNutrition(nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator);
            Assert.Equal(actualH.SourceCycle,arm.FirstNutrition.SourceCycle);
            Assert.Equal(actualH.Intake.ToArray(),arm.FirstNutrition.Intake.ToArray());
            Assert.Equal(actualH.Records.ToArray(),arm.FirstNutrition.Records.ToArray());
            var two=fork.Advance(commands);
            // In this capital-free fixture the second supply is exact.
            // Native second freight can evolve; do not claim market parity
            // against the intentionally frozen second-close paths.
            foreach(var group in arm.SecondProduction.GroupBy(r=>(r.Node,r.Owner,r.Commodity)))
            {
                ulong expected=group.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
                ulong actual=two.Witness.Supply.Where(l=>l.Tile==group.Key.Node&&l.Owner==group.Key.Owner&&
                    l.Commodity==group.Key.Commodity).Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn));
                Assert.Equal(expected,actual);
            }
            Assert.Equal(arm.FirstNutrition.SourceCycle+1UL,arm.SecondNutrition.SourceCycle);
            Assert.Equal(arm.First.Result(owner)+arm.SecondGoods.Aggregate(BigInteger.Zero,
                (sum,g)=>sum+g.Finances.Single(f=>f.Owner==owner).OperatingResultScaled),arm.Result(owner));
        }
        Assert.Same(opening,session.Current);
        Assert.True(horizon.IsCurrent);
        Assert.True(read.IsCurrent);
        var selected=horizon.Improvement;
        var expectedOrders=selected?.First.Choice?.Orders??Array.Empty<SuefLocalOccupationOrder>();
        Assert.Equal(expectedOrders.ToArray(),horizon.SelectOrders(BigInteger.Zero).ToArray());
        Assert.Empty(horizon.SelectOrders(BigInteger.Max(BigInteger.Zero,
            (selected?.Result(owner)??horizon.Baseline.Result(owner))-horizon.Baseline.Result(owner))));
        Assert.Throws<ArgumentOutOfRangeException>(()=>horizon.SelectOrders(-BigInteger.One));

        var control=session.ForkForDiagnostics();
        Assert.Throws<InvalidOperationException>(()=>control.AdvanceWithTileNutritionHorizon(horizon,BigInteger.Zero,commands));
        var controlClose=control.Advance(commands,occupationOrders:expectedOrders);
        var manual=session.ForkForDiagnostics();
        var manualPaths=manual.CaptureMultiOwnerTerritorialPaths(2,2L,int.MaxValue);
        var manualHorizon=manual.PreviewTileNutritionHorizon(manualPaths,owner,node,first.Id,100,1000L);
        var explicitOrders=change.Choice!.Orders;
        var explicitControl=session.ForkForDiagnostics().Advance(commands,occupationOrders:explicitOrders);
        var manualClose=manual.AdvanceWithTileNutritionHorizon(manualHorizon,BigInteger.Zero,commands,
            occupationOrders:explicitOrders);
        Assert.True(manualClose.DeferredForExplicitOrders);
        Assert.Empty(manualClose.SubmittedAutomaticOrders);
        Assert.Equal(explicitControl.Hash,manualClose.Publication.Hash);
        Assert.Same(opening,session.Current);

        var scheduled=session.ForkForDiagnostics();
        var request=new SuefTileAutomationRequest(owner,2,2L,int.MaxValue,100,1000L,BigInteger.Zero);
        var scheduledClose=scheduled.AdvanceWithTileAutomation(request,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,scheduledClose.Status);
        Assert.Equal(node,scheduledClose.AssessedTile!.Value);
        Assert.Equal(controlClose.Hash,scheduledClose.Publication.Hash);
        Assert.Equal(expectedOrders.ToArray(),scheduledClose.SubmittedAutomaticOrders.ToArray());
        Assert.Equal(0,scheduledClose.RemainingTiles);
        var deferred=session.ForkForDiagnostics();
        var ordinary=session.ForkForDiagnostics().Advance(commands);
        var deferredClose=deferred.AdvanceWithTileAutomation(request with {MaxQuotes=1},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,deferredClose.Status);
        Assert.Equal(SuefTerritorialBudgetLimit.OccupationWork,deferredClose.BudgetLimit!.Value);
        Assert.Equal(ordinary.Hash,deferredClose.Publication.Hash);
        Assert.Equal(1,deferredClose.RemainingTiles);
        Assert.Empty(deferredClose.SubmittedAutomaticOrders);
        var resumed=deferred.AdvanceWithTileAutomation(request,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,resumed.Status);
        Assert.Equal(node,resumed.AssessedTile!.Value);
        Assert.Equal(0,resumed.RemainingTiles);
        var explicitScheduled=session.ForkForDiagnostics().AdvanceWithTileAutomation(
            request with {MaxQuotes=1},commands,occupationOrders:explicitOrders);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,explicitScheduled.Status);
        Assert.Equal(explicitControl.Hash,explicitScheduled.Publication.Hash);
        Assert.Empty(explicitScheduled.SubmittedAutomaticOrders);

        // Retention margin only for this diagnostic: test scheduling
        // without changing the workforce/commodity fixture.
        var retainMargin=BigInteger.Pow(10,50);
        var collectiveRequest=new SuefCollectiveTileAutomationRequest(new[]{
            new SuefTileAutomationOwner(foreign,retainMargin),
            new SuefTileAutomationOwner(owner,retainMargin)},2,2L,int.MaxValue,100,1000L);
        var collective=session.ForkForDiagnostics();
        var reversed=session.ForkForDiagnostics();
        var firstScheduled=collective.AdvanceWithCollectiveTileAutomation(collectiveRequest,commands);
        var reversedFirst=reversed.AdvanceWithCollectiveTileAutomation(
            collectiveRequest with {Owners=collectiveRequest.Owners.Reverse().ToArray()},commands);
        Assert.Equal(owner,firstScheduled.AssessedOwner!.Value);
        Assert.Equal(node,firstScheduled.AssessedTile!.Value);
        Assert.Equal(firstScheduled.Publication.Hash,reversedFirst.Publication.Hash);
        Assert.Equal(SuefTerritorialAutomationStatus.AwaitingRotation,
            firstScheduled.Owners.Single(o=>o.Owner==foreign).Status);
        Assert.Empty(firstScheduled.SubmittedAutomaticOrders);
        var secondScheduled=collective.AdvanceWithCollectiveTileAutomation(collectiveRequest,commands);
        Assert.Equal(foreign,secondScheduled.AssessedOwner!.Value);
        Assert.Equal(source,secondScheduled.AssessedTile!.Value);
        Assert.Equal(opening.Revision+2UL,secondScheduled.Publication.State.Revision);
        var scoped=session.ForkForDiagnostics();
        var foreignProvince=opening.Workers.Workers.Single(w=>w.Owner==foreign).CellId;
        var scopedRequest=collectiveRequest with {Owners=new[]{
            new SuefTileAutomationOwner(owner,retainMargin,EnabledProvinces:Array.Empty<StrategicCellId>()),
            new SuefTileAutomationOwner(foreign,retainMargin,EnabledProvinces:new[]{foreignProvince})}};
        var scopedClose=scoped.AdvanceWithCollectiveTileAutomation(scopedRequest,commands);
        Assert.Equal(foreign,scopedClose.AssessedOwner!.Value);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,scopedClose.Owners.Single(o=>o.Owner==owner).Status);
        var allManual=session.ForkForDiagnostics().AdvanceWithCollectiveTileAutomation(
            scopedRequest with {Owners=scopedRequest.Owners.Select(o=>o with {EnabledProvinces=Array.Empty<StrategicCellId>()}).ToArray()},
            commands);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,allManual.Status);
        Assert.Null(allManual.AssessedOwner);
        Assert.Equal(ordinary.Hash,allManual.Publication.Hash);
        Assert.Same(opening,session.Current);

        var automaticClose=session.AdvanceWithTileNutritionHorizon(horizon,BigInteger.Zero,commands);
        Assert.False(automaticClose.DeferredForExplicitOrders);
        Assert.Equal(expectedOrders.ToArray(),automaticClose.SubmittedAutomaticOrders.ToArray());
        Assert.Equal(controlClose.Hash,automaticClose.Publication.Hash);
        Assert.Equal(control.SpecializationDigest,session.SpecializationDigest);
        Assert.Throws<InvalidOperationException>(()=>session.AdvanceWithTileNutritionHorizon(horizon,BigInteger.Zero,commands));
        Assert.False(read.IsCurrent);
        Assert.False(horizon.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>read.RequireMatches(session));
        Assert.Throws<InvalidOperationException>(()=>horizon.RequireMatches(session));
    }
}
