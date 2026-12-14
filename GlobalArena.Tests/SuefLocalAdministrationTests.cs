using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLocalAdministrationTests
{
    [Fact]
    public void NativeOpeningProjectsOwnNucleusWithoutCreatingTerritorialClaimsOrOrders()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();
        var session=game.Session;
        var owner=config.Human;
        var genesis=session.Current;
        var founder=Assert.Single(genesis.Workers.Workers,w=>w.Owner==owner);
        var first=SuefLocalAdministration.Read(session,owner);
        Assert.False(first.HasAcceptedClose);
        var node=Assert.Single(first.Nodes);
        Assert.Equal(founder.TacticalTileId!.Value,node.Node);
        Assert.Equal(founder.Id,Assert.Single(node.StationaryWorkers));
        Assert.False(node.HasProductiveCapital);
        Assert.Empty(first.DomesticLinks);
        Assert.Same(genesis,session.Current);
        foreach(var rival in config.Roster.Civilizations.Where(c=>c!=owner))
        {
            var other=Assert.Single(SuefLocalAdministration.Read(session,rival).Nodes);
            Assert.NotEqual(node.Node,other.Node);
        }
        for(int turn=0;turn<5;turn++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();
        game.Player.Advance();
        var opening=session.Current;
        var accepted=session.LatestAccepted!;
        var before=game.Player.CaptureContinuation();
        var reading=SuefLocalAdministration.Read(session,owner);
        Assert.True(reading.HasAcceptedClose);
        Assert.Equal(opening.Revision,reading.Revision);
        Assert.Equal(2,Assert.Single(reading.Nodes).StationaryWorkers.Count);
        Assert.Empty(reading.DomesticLinks);
        Assert.Same(opening,session.Current);
        Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(before.OpeningHash,game.Player.CaptureContinuation().OpeningHash);
        Assert.Equal(7,session.Accepted.Count);
    }

    [Fact]
    public void DirectionCommodityAndOwnerArePreservedWithoutMergingAdjacentNuclei()
    {
        var owner=new CivilizationId(1U);
        var rival=new CivilizationId(2U);
        var g=new GoldbergParameters(48,0);
        var a=new PhysicalTacticalTileId(g,new StrategicCellId(1UL));
        var b=new PhysicalTacticalTileId(g,new StrategicCellId(2UL));
        var c=new PhysicalTacticalTileId(g,new StrategicCellId(3UL));
        var wheat=new CommodityId(3U);
        var stone=new CommodityId(2U);
        SuefAdministrativeTradeObservation Row(CivilizationId seller,CivilizationId buyer,
            PhysicalTacticalTileId source,PhysicalTacticalTileId target,CommodityId item,int goods,int freight,int toll)
            =>new(seller,buyer,source,target,item,goods,freight,toll);
        var evidence=new[]{
            Row(owner,owner,a,b,wheat,5,2,1),Row(owner,owner,a,b,wheat,7,3,0),
            Row(owner,owner,b,a,wheat,4,1,0),Row(owner,owner,a,b,stone,2,1,0),
            Row(owner,owner,a,a,wheat,99,0,0),Row(owner,rival,a,c,wheat,99,1,0),
            Row(rival,owner,c,a,wheat,99,1,0),Row(rival,rival,c,b,wheat,99,1,0),
            Row(owner,owner,a,c,wheat,0,0,0)};
        var links=SuefLocalAdministration.ProjectLinks(owner,evidence);
        Assert.Equal(3,links.Count);
        Assert.Equal(links.ToArray(),SuefLocalAdministration.ProjectLinks(owner,evidence.Reverse()).ToArray());
        var outward=Assert.Single(links,l=>l.Source==a && l.Destination==b && l.Item==wheat);
        Assert.Equal(new BigInteger(12),outward.GoodsMicro);
        Assert.Equal(new BigInteger(5),outward.PhysicalFreightScaled);
        Assert.Equal(BigInteger.One,outward.ExternalTollsScaled);
        Assert.Contains(links,l=>l.Source==b && l.Destination==a && l.Item==wheat);
        Assert.Contains(links,l=>l.Source==a && l.Destination==b && l.Item==stone);
        Assert.DoesNotContain(links,l=>l.Source==c || l.Destination==c);
    }
}
