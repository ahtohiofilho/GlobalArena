using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileMigrationAdmissionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArrivalRespectsDestinationWithoutRefusingMovement(bool slow)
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
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary);
        SuefConsecutiveEconomicSession Start()=>new(genesis,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        var session=Start();session.Advance(commands);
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
        var retained=Arrive(matching);
        Assert.Equal(PhysicalWorkerActivity.Other,arrived.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        Assert.Equal(PhysicalWorkerActivity.Producing,retained.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        Assert.DoesNotContain(arrived.Witness.Timeline,s=>s.Worker==migrant.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        if(!slow)
        {
            Assert.Contains(arrived.Witness.Timeline,s=>s.Worker==migrant.Id&&s.Node==node&&
                s.Activity==PhysicalWorkerActivity.Other&&s.DurationMicro==500_000U);
            Assert.Contains(retained.Witness.Timeline,s=>s.Worker==migrant.Id&&s.Node==node&&
                s.Activity==PhysicalWorkerActivity.Producing&&s.DurationMicro==500_000U);
        }
        Assert.Equal(first.Commodity,session.TileSpecialization!.Read(node)!.Item);
        Assert.Equal(migrant.Commodity,session.TileSpecialization.Read(source)!.Item);
        var joined=session.Advance(commands,occupationOrders:new[]{new SuefLocalOccupationOrder(owner,migrant.Id,node,
            first.Occupation!.Value,first.Commodity)});
        Assert.Equal(PhysicalWorkerActivity.Producing,joined.State.Workers.Workers.Single(w=>w.Id==migrant.Id).Activity);
        using var stream=new MemoryStream();
        SuefEconomicReplayArchive.Write(stream,session);stream.Position=0;
        var replay=SuefEconomicReplayArchive.Read(stream,geography,time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        Assert.Equal(joined.Hash,replay.LatestAccepted!.Hash);
        Assert.Equal(session.SpecializationDigest,replay.SpecializationDigest);
    }
}
