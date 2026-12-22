using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileOpportunityAccountingTests
{
    [Fact]
    public void RealizedBurdenDistinguishesUnmetFromUnknownAndUsesOwnerScopedSignedDeltas()
    {
        var owner=new CivilizationId(1);var other=new CivilizationId(2);
        var node=new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(1));
        var item=new CommodityId(1);var unmetItem=new CommodityId(2);var unknownItem=new CommodityId(3);
        SuefRealizedMaintenance.Bucket Bucket(CivilizationId who,CommodityId good,ulong d,ulong received,ulong? price)
            =>new(who,node,good,price,FoundationRealizedMaintenance.Evaluate(d,received,price),
                Array.Empty<SuefRealizedMaintenance.Share>());
        var partial=Bucket(owner,item,100,40,5);
        var unmet=Bucket(owner,unmetItem,100,0,null);
        var foreign=Bucket(other,item,100,100,100);
        var accounting=new SuefTileOpportunityAccounting(true,new[]{partial,unmet,foreign});
        var add=accounting.Maintenance(owner,node,item,25);
        var remove=accounting.Maintenance(owner,node,item,-25);
        Assert.Equal((BigInteger?)500_000,add.CostScaled);
        Assert.Equal((BigInteger?)(-500_000),remove.CostScaled);
        Assert.Equal((BigInteger?)BigInteger.Zero,SuefTileOpportunityAccounting.Total(new[]{add,remove}));
        var noDelivery=accounting.Maintenance(owner,node,unmetItem,25);
        Assert.Equal((BigInteger?)BigInteger.Zero,noDelivery.CostScaled);
        Assert.Equal(100UL,noDelivery.Observation!.UnmetMicro);
        Assert.Equal(new BigInteger(25),noDelivery.DemandChangeMicro);
        var unknown=accounting.Maintenance(owner,node,unknownItem,25);
        Assert.Null(unknown.Observation);
        Assert.Null(unknown.CostScaled);
        Assert.Null(SuefTileOpportunityAccounting.Total(new[]{add,unknown}));
        Assert.Equal((BigInteger?)BigInteger.Zero,accounting.Maintenance(owner,node,unknownItem,0).CostScaled);
        Assert.Equal((BigInteger?)25_000_000,accounting.Maintenance(other,node,item,25).CostScaled);
        var disabled=new SuefTileOpportunityAccounting(false,null);
        Assert.Equal((BigInteger?)BigInteger.Zero,disabled.Maintenance(owner,node,unknownItem,25).CostScaled);
        Assert.Throws<InvalidOperationException>(()=>new SuefTileOpportunityAccounting(true,null));
    }
}
