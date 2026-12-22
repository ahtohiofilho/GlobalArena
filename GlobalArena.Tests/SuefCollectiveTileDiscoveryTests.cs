using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCollectiveTileDiscoveryTests
{
    [Fact]
    public void SharedBudgetRotatesOwnersWithoutExtraClosesAndPreservesManualPriority()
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
        var limits=new SuefTileShortlistLimits(1,1000,10000L,2,2L,int.MaxValue,3,4);
        SuefTileDiscoveryRequest Request(CivilizationId who)=>new(who,2,0,
            SuefTileFinalistObjective.CashAndSurvivingCapital,BigInteger.Pow(10,100),limits,
            true,false,false,null,null,Array.Empty<ulong>());
        var request=new SuefCollectiveTileDiscoveryRequest(new[]{Request(foreign),Request(owner)},limits);
        var collective=session.ForkForDiagnostics();
        var reverse=session.ForkForDiagnostics();
        var ordinary=session.ForkForDiagnostics();
        var expected=ordinary.Advance(commands);
        var a=collective.AdvanceWithCollectiveTileDiscovery(request,commands);
        Assert.Equal(owner,a.AssessedOwner);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,a.Status);
        Assert.Equal(SuefTerritorialAutomationStatus.AwaitingRotation,a.Owners.Single(r=>r.Owner==foreign).Status);
        Assert.Single(a.Review!.Specializations);
        Assert.Equal(1,a.Review.Shortlist!.ExaminedCandidates);
        Assert.InRange(a.Review.Shortlist.Review.NativeCloseCount,0,limits.MaxNativeCloses);
        Assert.Null(a.Review.Decision.Selected);
        Assert.Equal(expected.Hash,a.Publication.Hash);
        Assert.Equal(opening.Revision+1UL,collective.Current.Revision);
        var b=reverse.AdvanceWithCollectiveTileDiscovery(request with {Owners=request.Owners.Reverse().ToArray()},commands);
        Assert.Equal(a.AssessedOwner,b.AssessedOwner);Assert.Equal(a.Publication.Hash,b.Publication.Hash);
        var fork=collective.ForkForDiagnostics();
        var next=collective.AdvanceWithCollectiveTileDiscovery(request,commands);
        Assert.Equal(foreign,next.AssessedOwner);
        Assert.Equal(ordinary.Advance(commands).Hash,next.Publication.Hash);
        Assert.Equal(opening.Revision+2UL,next.Publication.State.Revision);
        Assert.Equal(next.Publication.Hash,fork.AdvanceWithCollectiveTileDiscovery(request,commands).Publication.Hash);
        // Manual activity between owner slots must not spend a review
        // or advance the owner cursor. Native explicit hash is the oracle.
        var manual=collective.ForkForDiagnostics();
        // A manual conversion must actually change productive intent
        // and authorize the entire incumbent tile, not one of its workers.
        // Obtain a viable alternative from the current opening.
        var orders=manual.PreviewTileOccupation(owner,node,first.Id,limits.MaxQuotes).Options
            .First(o=>o.Orders.Count>0).Orders.ToArray();
        Assert.Equal(2,orders.Length);
        var manualControl=collective.ForkForDiagnostics().Advance(commands,occupationOrders:orders);
        var explicitClose=manual.AdvanceWithCollectiveTileDiscovery(request,commands,occupationOrders:orders);
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,explicitClose.Status);
        Assert.Null(explicitClose.AssessedOwner);Assert.Null(explicitClose.Review);
        Assert.Equal(manualControl.Hash,explicitClose.Publication.Hash);
        Assert.Equal(owner,manual.AdvanceWithCollectiveTileDiscovery(request,commands).AssessedOwner);
        // A refused owner cannot monopolize subsequent collective closes.
        var tight=limits with {MaxQuotes=1};
        var budget=new SuefCollectiveTileDiscoveryRequest(request.Owners.Select(r=>r with {Limits=tight}).ToArray(),tight);
        var deferred=session.ForkForDiagnostics();
        var d=deferred.AdvanceWithCollectiveTileDiscovery(budget,commands);
        Assert.Equal(owner,d.AssessedOwner);Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,d.Status);
        Assert.Null(d.Review!.Shortlist);Assert.Equal(expected.Hash,d.Publication.Hash);
        Assert.Equal(foreign,deferred.AdvanceWithCollectiveTileDiscovery(budget,commands).AssessedOwner);
        var scoped=session.ForkForDiagnostics();
        var scope=request with {Owners=new[]{Request(owner) with {EnabledProvinces=Array.Empty<StrategicCellId>()},Request(foreign)}};
        var only=scoped.AdvanceWithCollectiveTileDiscovery(scope,commands);
        Assert.Equal(foreign,only.AssessedOwner);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,only.Owners.Single(r=>r.Owner==owner).Status);
        var noOwner=session.ForkForDiagnostics().AdvanceWithCollectiveTileDiscovery(
            request with {Owners=Array.Empty<SuefTileDiscoveryRequest>()},commands);
        Assert.Null(noOwner.AssessedOwner);Assert.Null(noOwner.Review);Assert.Equal(expected.Hash,noOwner.Publication.Hash);
        Assert.Throws<ArgumentException>(()=>session.AdvanceWithCollectiveTileDiscovery(
            request with {Owners=new[]{Request(owner),Request(owner)}},commands));
        Assert.Throws<ArgumentException>(()=>session.AdvanceWithCollectiveTileDiscovery(
            request with {Owners=new[]{Request(owner),Request(foreign) with {Limits=tight}}},commands));
        Assert.Same(opening,session.Current);
    }
}
