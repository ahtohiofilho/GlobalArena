using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefConnectedEconomyTests
{
    private readonly ITestOutputHelper _output;
    public SuefConnectedEconomyTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativeManualSplitRetainsPhysicalDemandAndReconcilesCivilization()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();var session=game.Session;var owner=config.Human;
        Assert.Null(SuefConnectedEconomy.Read(session,owner));
        for(int turn=0;turn<5;turn++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();game.Player.Advance();
        var people=session.Current.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,people.Length);
        var origin=people[0].TacticalTileId!.Value;
        Assert.Equal(origin,people[1].TacticalTileId!.Value);
        var geography=game.Geography;var surface=geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId? target=null;
        foreach(var neighbor in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
        {
            var candidate=new PhysicalTacticalTileId(topology.Parameters,neighbor);
            try { game.Player.QueueMove(people[1].Id,candidate); target=candidate; break; }
            catch(ArgumentException) { }
        }
        Assert.NotNull(target);
        game.Player.Advance();
        for(int turn=0;turn<12 && session.Current.EdgeTravels.Pending.Any(p=>p.Owner==owner);turn++)
            game.Player.Advance();
        Assert.Equal(target!.Value,session.Current.Workers.Workers.Single(w=>w.Id==people[1].Id).TacticalTileId!.Value);
        game.Player.Advance(); // first full interval after actual arrival
        var opening=session.Current;var close=session.LatestAccepted!;
        var reading=Assert.IsType<SuefConnectedEconomyReading>(SuefConnectedEconomy.Read(session,owner));
        Assert.Equal(2,SuefLocalAdministration.Read(session,owner).Nodes.Count);
        Assert.Equal(2,reading.Rows.Where(r=>r.DemandMicro>0).Select(r=>r.Node).Distinct().Count());
        Assert.True(reading.MaintenanceSettled);
        Assert.Equal(close.Sustainability!.Finances.Single(f=>f.Owner==owner).OperatingResultScaled,
            reading.ObservedOperatingResultScaled!.Value);
        foreach(var row in reading.Rows)
        {
            Assert.Equal(row.ReceivedMicro,row.SameNodeReceivedMicro+row.DomesticIntertileReceivedMicro+row.ImportedMicro);
            Assert.Equal(row.DemandMicro,row.MaintainedMicro+row.UnmetMicro);
            Assert.Equal(row.ReceivedMicro,row.MaintainedMicro+row.ExcessMicro);
        }
        foreach(var item in reading.Rows.GroupBy(r=>r.Item))
            Assert.Equal(item.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.DomesticIntertileSoldMicro),
                item.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.DomesticIntertileReceivedMicro));
        Assert.Same(opening,session.Current);Assert.Same(close,session.LatestAccepted);
        _output.WriteLine($"J6C4B RESULT seed=20261013 turn={opening.Revision} nodes=2 rows={reading.Rows.Count} domestic_positive={reading.Rows.Count(r=>r.DomesticIntertileReceivedMicro>0)} operating_scaled={reading.ObservedOperatingResultScaled} reconciled=true");
    }

    [Fact]
    public void DetachedReceiptsDistinguishAccessFromProductionAndPreserveMissingMaintenance()
    {
        var own=new CivilizationId(1UL);var other=new CivilizationId(2UL);
        var g=new GoldbergParameters(48,0);
        var a=new PhysicalTacticalTileId(g,new StrategicCellId(1UL));
        var b=new PhysicalTacticalTileId(g,new StrategicCellId(2UL));
        var item=new CommodityId(3U);
        var needs=new[]{new FoundationPhysicalCommodityDemandLine(a,own,item,1,10UL),
            new FoundationPhysicalCommodityDemandLine(b,own,item,1,10UL)};
        var sales=new[]{
            new FoundationPhysicalEconomicAccountingLine(1UL,own,own,a,b,item,7UL,1UL,70,10,5,2,53),
            new FoundationPhysicalEconomicAccountingLine(2UL,other,own,a,b,item,4UL,1UL,40,1,1,1,37),
            new FoundationPhysicalEconomicAccountingLine(3UL,own,other,a,b,item,2UL,1UL,20,3,1,1,15)};
        var rows=SuefConnectedEconomy.Project(own,needs,Array.Empty<FoundationPhysicalSupplyLot>(),sales,null);
        var source=Assert.Single(rows,r=>r.Node==a);
        var destination=Assert.Single(rows,r=>r.Node==b);
        Assert.Equal(BigInteger.Zero,destination.ProducedMicro);
        Assert.Equal(new BigInteger(11),destination.ReceivedMicro);
        Assert.Equal(new BigInteger(7),destination.DomesticIntertileReceivedMicro);
        Assert.Equal(new BigInteger(4),destination.ImportedMicro);
        Assert.Equal(BigInteger.One,destination.ExcessMicro);
        Assert.Equal(new BigInteger(10),source.UnmetMicro);
        Assert.Equal(new BigInteger(68),source.SellerNetScaled);
        Assert.Equal(new BigInteger(13),source.PhysicalFreightScaled);
        Assert.Null(source.OperatingContributionBeforeTollIncomeScaled);
        Assert.Null(destination.MaintenanceBurdenScaled);
    }
}
