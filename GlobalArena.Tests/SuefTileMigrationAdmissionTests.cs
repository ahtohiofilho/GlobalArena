using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileMigrationAdmissionTests
{
    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void ArrivalRespectsDestinationWithoutRefusingMovement(bool slow,bool settleMaintenance)
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var first=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=first.Owner;var node=first.TacticalTileId!.Value;
        var surface=geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        WorldState.SuefGenesisExploration? genesis=null;
        PhysicalWorkerRuntimeRecord? migrant=null;
        var candidates=topology.Cells[checked((int)node.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(id=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.Land)
            .Select(id=>new PhysicalTacticalTileId(topology.Parameters,id))
            .Where(tile=>primary.Quote(tile,first.Occupation!.Value,first.Commodity).WholeTurnOutput>0UL)
            .SelectMany(tile=>primary.Crops.Values.Where(item=>item!=first.Commodity).Select(item=>(Tile:tile,Item:item,
                Output:primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput)))
            .Where(c=>c.Output>0UL).OrderByDescending(c=>c.Output)
            .ThenBy(c=>c.Tile.FineStrategicCellId.Value).ThenBy(c=>c.Item.Value);
        foreach(var c in candidates)
        {
            var region=geography.Boards.Where(p=>p.Value.Contains(c.Tile.FineStrategicCellId))
                .OrderBy(p=>p.Key.Value).First().Key;
            var other=new PhysicalWorkerRuntimeRecord(new(first.Id.Value+1UL),owner,region,c.Item,c.Output,
                PhysicalWorkerActivity.Producing,first.DemandMultiplierMicro,c.Tile,PhysicalWorkerOccupation.Agriculture);
            var proposed=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
                new PhysicalWorkerRuntimeState(new[]{first,other},true,true),rules.Nutrition);
            if(!proposed.KnownLand(owner).Crossings.Any(e=>
                (e.A==node&&e.B==c.Tile)||(e.B==node&&e.A==c.Tile)))continue;
            genesis=proposed;migrant=other;break;
        }
        Assert.NotNull(genesis);Assert.NotNull(migrant);
        var source=migrant!.TacticalTileId!.Value;
        var step=new SuefFounderStep(owner,migrant.Id,source,node);
        int effort=genesis!.QuoteTimedStep(step).Effort;
        var time=new SuefPhysicalCalendarPolicy(slow?1U:checked((uint)(effort*2)));
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:settleMaintenance?rules.InventoryDemand:null,
            capitalTrackingInertiaDenominator:settleMaintenance?rules.CapitalLossPolicy!.Inertia.Denominator:null,
            capitalLossPreviewPolicy:settleMaintenance?rules.CapitalLossPolicy:null,
            settleExperimentalMaintenance:settleMaintenance);
        SuefConsecutiveEconomicSession Start()=>new(genesis,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        var session=Start();session.Advance(commands);
        var opening=session.Current;
        Assert.Throws<InvalidOperationException>(()=>session.AssessTileMigration(step,4_000_000UL,BigInteger.Zero,1));
        var estimate=session.AssessTileMigration(step,4_000_000UL,BigInteger.Zero,200);
        Assert.Equal(time.DurationMicro(effort),estimate.DelayMicro);
        Assert.InRange(estimate.QuoteCount,1,estimate.QuoteBound);
        Assert.Same(opening,session.Current);
        Assert.True(estimate.IsCurrent);
        Assert.Equal(first.Commodity,Assert.Single(estimate.Arrive.Production,r=>r.Worker==migrant.Id).Commodity);
        Assert.Equal(node,Assert.Single(estimate.Arrive.Production,r=>r.Worker==migrant.Id).Node);
        Assert.DoesNotContain(estimate.Travel.Production,r=>r.Worker==migrant.Id);
        Assert.Equal(estimate.Stay.Markets.Where(r=>r.Node==source).Select(r=>r.DemandMicro),
            estimate.Travel.Markets.Where(r=>r.Node==source).Select(r=>r.DemandMicro));
        var stationary=session.ForkForDiagnostics();
        Assert.Throws<InvalidOperationException>(()=>estimate.RequireMatches(stationary));
        var stayed=stationary.Advance(commands);
        foreach(var market in estimate.Stay.Markets)
            Assert.Equal(market.OwnSupplyMicro,stayed.Witness.Supply.Where(l=>l.Tile==market.Node&&l.Commodity==market.Item)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)));
        Assert.NotEmpty(estimate.ArrivalMaintenanceChanges);
        foreach(var pair in estimate.ArrivalMaintenanceChanges.GroupBy(c=>c.Item))
            Assert.Equal(BigInteger.Zero,pair.Aggregate(BigInteger.Zero,(sum,c)=>sum+c.DemandChangeMicro));
        if(settleMaintenance)
        {
            var buckets=session.LatestAccepted!.Maintenance!.Buckets.ToDictionary(b=>(b.Owner,b.Node,b.Item),b=>b.Market);
            foreach(var change in estimate.ArrivalMaintenanceChanges)
            {
                var observed=buckets.GetValueOrDefault((owner,change.Node,change.Item));
                Assert.Equal(observed,change.Observation);
                BigInteger? expectedCost=observed is null?null:
                    change.DemandChangeMicro*observed.BurdenScaled/observed.DemandMicro;
                Assert.Equal(expectedCost,change.CostScaled);
            }
        }
        else Assert.Equal((BigInteger?)BigInteger.Zero,estimate.ArrivalMaintenanceDeltaScaled);
        if(estimate.Score is { } score)
        {
            ulong delay=Math.Min(4_000_000UL,estimate.DelayMicro);
            Assert.Equal((estimate.Arrive.ReceiptProxyScaled-estimate.Stay.ReceiptProxyScaled-estimate.ArrivalMaintenanceDeltaScaled!.Value)*(4_000_000UL-delay)-
                (estimate.Stay.ReceiptProxyScaled-estimate.Travel.ReceiptProxyScaled)*delay,score.IncrementalMoneyNumerator);
            Assert.Equal(BigInteger.Zero,score.Quote.UpfrontMoneyScaled);
        }
        // Compare the bounded host's actual publication with a native
        // close using exactly the chosen ordinary movement command.
        var request=new SuefTileMigrationAutomationRequest(owner,4_000_000UL,BigInteger.Zero,2,200);
        var automatic=session.ForkForDiagnostics();
        var automaticClose=automatic.AdvanceWithTileMigrationAutomation(request,commands);
        // The maintenance-settled fixture can spend more than it earns.
        // The actual opening reserve gate precedes candidate/quote budgets.
        // Keep both cash-admitted and cash-refused paths explicit.
        bool cashSatisfied=opening.Treasury.Get(owner).CashScaled>=request.MinimumCashScaled;
        Assert.Equal(cashSatisfied,estimate.CashReserveSatisfied);
        if(!settleMaintenance)Assert.True(cashSatisfied);
        if(cashSatisfied)
        {
            Assert.Equal(SuefTerritorialAutomationStatus.Planned,automaticClose.Status);
            Assert.InRange(automaticClose.ExaminedCandidates,1,request.MaxCandidateChecks);
            Assert.InRange(automaticClose.EstimatedCandidates,0,automaticClose.ExaminedCandidates);
            Assert.InRange(automaticClose.QuoteCount,0,request.MaxQuotes);
            Assert.InRange(automaticClose.SubmittedAutomaticMoves.Count,0,1);
            foreach(var move in automaticClose.SubmittedAutomaticMoves)
                Assert.True(session.AssessTileMigration(move,request.HorizonMicro,BigInteger.Zero,200).Improving);
            var direct=session.ForkForDiagnostics().Advance(automaticClose.SubmittedAutomaticMoves);
            Assert.Equal(direct.Hash,automaticClose.Publication.Hash);

            var deferred=session.ForkForDiagnostics();
            var deferredClose=deferred.AdvanceWithTileMigrationAutomation(request with {MaxQuotes=1},commands);
            Assert.Equal(SuefTerritorialAutomationStatus.BudgetDeferred,deferredClose.Status);
            Assert.Equal(0,deferredClose.ExaminedCandidates);
            Assert.Equal(0,deferredClose.QuoteCount);
            Assert.True(deferredClose.RemainingCandidates>0);
            Assert.Empty(deferredClose.SubmittedAutomaticMoves);
            Assert.Equal(stayed.Hash,deferredClose.Publication.Hash);
            var retried=deferred.AdvanceWithTileMigrationAutomation(request,commands);
            Assert.True(retried.Triggers.HasFlag(SuefTerritorialAutomationTrigger.PendingSweep));
            Assert.InRange(retried.ExaminedCandidates,1,request.MaxCandidateChecks);
        }
        else
        {
            Assert.Equal(SuefTerritorialAutomationStatus.QuietOpening,automaticClose.Status);
            Assert.Equal(0,automaticClose.ExaminedCandidates);
            Assert.Equal(0,automaticClose.EstimatedCandidates);
            Assert.Equal(0,automaticClose.QuoteCount);
            Assert.Empty(automaticClose.SubmittedAutomaticMoves);
            Assert.Equal(stayed.Hash,automaticClose.Publication.Hash);
            var deferred=session.ForkForDiagnostics().AdvanceWithTileMigrationAutomation(
                request with {MaxQuotes=1},commands);
            Assert.Equal(SuefTerritorialAutomationStatus.QuietOpening,deferred.Status);
            Assert.Equal(0,deferred.ExaminedCandidates);
            Assert.Equal(0,deferred.QuoteCount);
            Assert.Empty(deferred.SubmittedAutomaticMoves);
            Assert.Equal(stayed.Hash,deferred.Publication.Hash);
        }

        var manual=session.ForkForDiagnostics().AdvanceWithTileMigrationAutomation(request with {MaxQuotes=1},new[]{step});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.Empty(manual.SubmittedAutomaticMoves);
        Assert.Equal(session.ForkForDiagnostics().Advance(new[]{step}).Hash,manual.Publication.Hash);
        var disabled=session.ForkForDiagnostics().AdvanceWithTileMigrationAutomation(
            request with {EnabledProvinces=Array.Empty<StrategicCellId>()},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.Equal(stayed.Hash,disabled.Publication.Hash);
        Assert.Same(opening,session.Current);

        var matching=Start();
        matching.Advance(commands,occupationOrders:new[]{new SuefLocalOccupationOrder(owner,migrant.Id,source,
            first.Occupation!.Value,first.Commodity)});
        SuefFirstEconomicPublication Arrive(SuefConsecutiveEconomicSession candidate)
        {
            var close=candidate.Advance(new[]{step});
            ulong remaining=time.DurationMicro(effort);
            while(remaining>1_000_000UL)
            {
                remaining-=1_000_000UL;
                Assert.Equal(PhysicalWorkerActivity.Traveling,close.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
                Assert.Equal(remaining,Assert.Single(close.State.EdgeTravels.Pending).RemainingMicro);
                close=candidate.Advance(commands);
            }
            Assert.Equal(node,close.State.Workers.Workers.Single(w=>w.Id==migrant.Id).TacticalTileId!.Value);
            Assert.Empty(close.State.EdgeTravels.Pending);
            return close;
        }
        var arrived=Arrive(session);
        Assert.False(estimate.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>estimate.RequireMatches(session));
        var retained=Arrive(matching);
        Assert.Equal(PhysicalWorkerActivity.Producing,arrived.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        Assert.Equal(first.Commodity,arrived.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Commodity);
        Assert.Equal(PhysicalWorkerActivity.Producing,retained.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        if(!slow)
        {
            Assert.Contains(arrived.Witness.Timeline,s=>s.Worker==migrant.Id&&s.Node==node&&
                s.Activity==PhysicalWorkerActivity.Producing&&s.DurationMicro==500_000U);
            Assert.Contains(retained.Witness.Timeline,s=>s.Worker==migrant.Id&&s.Node==node&&
                s.Activity==PhysicalWorkerActivity.Producing&&s.DurationMicro==500_000U);
        }
        Assert.Equal(first.Commodity,session.TileSpecialization!.Read(node)!.Item);
        Assert.Equal(migrant.Commodity,session.TileSpecialization.Read(source)!.Item);
        var joined=session.Advance(commands);
        Assert.Equal(PhysicalWorkerActivity.Producing,joined.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        using var stream=new MemoryStream();
        SuefEconomicReplayArchive.Write(stream,session);stream.Position=0;
        var replay=SuefEconomicReplayArchive.Read(stream,geography,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        Assert.Equal(joined.Hash,replay.LatestAccepted!.Hash);
        Assert.Equal(session.SpecializationDigest,replay.SpecializationDigest);
    }
}
