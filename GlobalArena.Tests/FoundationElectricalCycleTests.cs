using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationElectricalCycleTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly StrategicTopology Topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(2,0));
    private static readonly IReadOnlyDictionary<CivilizationId,uint> Taxes=new Dictionary<CivilizationId,uint>{{A,1000U},{B,0U}};
    private static PhysicalTacticalTileId Tile(StrategicCellId id)=>new(Topology.Parameters,id);
    private static FoundationElectricalInstallation Empty()=>new(Topology,new[]{A,B},
        Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,100UL,100UL,1_000_000UL)));
    private static (PhysicalTacticalTileId Source,PhysicalTacticalTileId Destination,PhysicalTacticalEdgeId Edge) Sites()
    {
        var e=Topology.Edges[0];
        return (Tile(e.IncidentCellIds[0]),Tile(e.IncidentCellIds[1]),new(Topology.Parameters,e.Id));
    }

    [Fact]
    public void FundWorkCommissionDispatchAndCombineUsingOneNativeTreasury()
    {
        var t=Sites();
        var opening=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(A,0UL),(B,0UL)})
            .CloseVerifiedSuefFirstCycle("test-cargo",new Dictionary<CivilizationId,BigInteger>{
                {A,GlobalArenaMoneyScale.FromMoneyMicro(300UL)},{B,GlobalArenaMoneyScale.FromMoneyMicro(300UL)}})
            .DebitVerifiedSuefMaintenance(1UL,new Dictionary<CivilizationId,BigInteger>{{A,0},{B,0}});
        var empty=Empty();
        var plant=empty.FundGenerator(opening,A,t.Source,FoundationGeneratorFamily.Solar,100UL);
        var line=plant.Installation.FundLine(plant.Treasury,A,t.Edge,100UL,new(100UL,80UL,1_000_000UL,500_000U));
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(100UL),line.Treasury.Get(A).CashScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(200UL),line.Treasury.Get(A).TotalInfrastructureInvestmentScaled);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(300UL),opening.Get(A).CashScaled);
        Assert.Throws<InvalidOperationException>(()=>line.Installation.FundGenerator(line.Treasury,A,t.Source,FoundationGeneratorFamily.Wind,101UL));
        Assert.Throws<ArgumentException>(()=>line.Installation.FundLine(line.Treasury,A,t.Edge,1UL,new(1UL,1UL,1UL,1U)));
        var demand=new[]{new FoundationElectricalDemand(new(B,t.Destination),100UL)};
        Assert.Empty(line.Installation.Close(demand,Taxes,4,4).Sales);
        Assert.Throws<InvalidOperationException>(()=>line.Installation.ActivateGenerator(A,1UL));
        Assert.Throws<InvalidOperationException>(()=>line.Installation.ActivateLine(A,t.Edge));
        var work=line.Installation.WorkGenerator(A,1UL,120UL);
        Assert.Equal(100UL,work.UsedWorkMicro);
        Assert.Equal(20UL,work.UnusedWorkMicro);
        var commissionedPlant=work.Installation.ActivateGenerator(A,1UL);
        Assert.Empty(commissionedPlant.Close(demand,Taxes,4,4).Sales);
        var lineWork=commissionedPlant.WorkLine(A,t.Edge,100UL);
        var complete=lineWork.Installation.ActivateLine(A,t.Edge);
        var close=complete.Close(demand,Taxes,4,4);
        Assert.Equal(new BigInteger(80),close.Balance.InjectedMicro);
        Assert.Equal(new BigInteger(40),close.Balance.DeliveredMicro);
        Assert.Equal(new BigInteger(40),close.Balance.LossMicro);
        Assert.Equal(60UL,Assert.Single(close.Receipts).Maintenance.UnmetMicro);
        var sale=Assert.Single(close.Sales);
        Assert.Equal(1_581_138UL,sale.PriceMicro);
        Assert.Equal((BigInteger)40*sale.PriceMicro*10_000U,sale.GrossScaled);
        Assert.Equal((BigInteger)40*sale.PriceMicro*1000U,sale.TaxScaled);
        Assert.Equal(sale.GrossScaled,close.Finances.Single(f=>f.Owner==B).BurdenScaled);
        var primaryCredits=new Dictionary<CivilizationId,BigInteger>{{A,123},{B,456}};
        var primaryBurdens=new Dictionary<CivilizationId,BigInteger>{{A,12},{B,45}};
        var combined=close.CombineWithPrimary(primaryCredits,primaryBurdens);
        var native=line.Treasury.CloseVerifiedSuefNextCycle(2UL,"test-cargo",combined.Credits)
            .DebitVerifiedSuefMaintenance(2UL,combined.Burdens);
        Assert.Equal(line.Treasury.Get(A).CashScaled+111+sale.GrossScaled,native.Get(A).CashScaled);
        Assert.Equal(line.Treasury.Get(B).CashScaled+411-sale.GrossScaled,native.Get(B).CashScaled);
        Assert.Equal(line.Treasury.Accounts.Aggregate(BigInteger.Zero,(s,r)=>s+r.CashScaled)+522,
            native.Accounts.Aggregate(BigInteger.Zero,(s,r)=>s+r.CashScaled));
        Assert.Equal(123,primaryCredits[A]);
    }

    [Fact]
    public void SharedTileUsesOnePriceAndUnservedDemandHasNoCharge()
    {
        var t=Sites();
        var opening=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(A,100UL),(B,0UL)});
        var funded=Empty().FundGenerator(opening,A,t.Source,FoundationGeneratorFamily.Solar,100UL);
        var ready=funded.Installation.WorkGenerator(A,1UL,100UL).Installation.ActivateGenerator(A,1UL);
        var result=ready.Close(new FoundationElectricalDemand[]{
            new(new(A,t.Source),100UL),new(new(B,t.Source),100UL),new(new(B,t.Destination),100UL)},Taxes,4,12);
        var local=result.Receipts.Where(r=>r.Demand.Demand.Site.Node==t.Source).ToArray();
        Assert.Equal(2,local.Length);
        Assert.All(local,r=>{Assert.Equal(50UL,r.Demand.DeliveredMicro);Assert.Equal((ulong?)1_414_213UL,r.PriceMicro);});
        var remote=Assert.Single(result.Receipts,r=>r.Demand.Demand.Site.Node==t.Destination);
        Assert.Null(remote.PriceMicro);
        Assert.Equal(BigInteger.Zero,remote.Maintenance.BurdenScaled);
        Assert.Equal(100UL,remote.Maintenance.UnmetMicro);
        Assert.Throws<ArgumentException>(()=>ready.Close(Array.Empty<FoundationElectricalDemand>(),
            new Dictionary<CivilizationId,uint>{{A,0}},1,0));
    }
}
