using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefNetworkSequentialMarketTests
{
    private static PhysicalTacticalTileId Node(ulong id)=>new(new GoldbergParameters(48,0),new StrategicCellId(id));
    private static readonly CivilizationId Owner=new(1UL);
    private static readonly CommodityId Item=new(3U);

    [Fact]
    public void TwoMarketsPreserveExistingSequentialReceiptPriceAndFinance()
    {
        var a=Node(2UL);var b=Node(1UL);
        var input=new[]{new SuefNetworkCommodityNode(a,1_000_000UL,1_000_000UL),
            new SuefNetworkCommodityNode(b,1_000_000UL,1_000_000UL)};
        const ulong rate=500_001UL;
        var rates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(a,b),rate},{(b,a),rate}};
        var pair=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeSequentialMarket.Evaluate(
            new(Item,1_000_000UL,1_000_000UL,1_000_000UL,1_000_000UL),Owner,a,b,rate,100U));
        var network=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,rates,100U,4L));
        var ar=network.Nodes.Single(n=>n.Input.Node==a);
        var br=network.Nodes.Single(n=>n.Input.Node==b);
        Assert.Equal(pair.OriginReceivedMicro,ar.ReceivedMicro);
        Assert.Equal(pair.DestinationReceivedMicro,br.ReceivedMicro);
        Assert.Equal(pair.OriginPriceMicro,ar.PriceMicro);
        Assert.Equal(pair.DestinationPriceMicro,br.PriceMicro);
        Assert.Equal(pair.OriginMaintenance,ar.Maintenance);
        Assert.Equal(pair.DestinationMaintenance,br.Maintenance);
        Assert.Equal(pair.OriginToDestinationMicro,network.Shipments.Single(s=>s.Source==a && s.Target==b).GoodsMicro);
        Assert.Equal(pair.DestinationToOriginMicro,network.Shipments.Single(s=>s.Source==b && s.Target==a).GoodsMicro);
        Assert.Equal(pair.GrossScaled,network.GrossScaled);
        Assert.Equal(pair.FreightScaled,network.FreightScaled);
        Assert.Equal(pair.OperatingResultScaled,network.OperatingResultScaled);
        Assert.Equal(pair.SequentialLots,network.Lots);
        Assert.Equal(4L,network.BuyerChecks);
        Assert.Equal(4L,network.BuyerCheckBound);
    }

    [Fact]
    public void ThreeMarketsRespectDirectedAccessAndConserveEverySource()
    {
        var a=Node(1UL);var b=Node(2UL);var c=Node(3UL);
        var input=new[]{new SuefNetworkCommodityNode(c,1_000_000UL,0UL),
            new SuefNetworkCommodityNode(b,1_000_000UL,600_000UL),
            new SuefNetworkCommodityNode(a,1_000_000UL,900_000UL)};
        // A can sell to B; B can sell to C. Do not infer A-to-C
        // or reverse paths merely because other quotes exist.
        var rates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(a,b),0UL},{(b,c),250_000UL}};
        Assert.Throws<InvalidOperationException>(()=>SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,rates,100U,5L));
        var result=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,rates,100U,6L));
        Assert.Equal(2,result.Lots);
        Assert.Equal(6L,result.BuyerChecks);
        Assert.Equal(6L,result.BuyerCheckBound);
        Assert.Contains(result.Shipments,s=>s.Source==a && s.Target==b && s.GoodsMicro>0UL);
        Assert.Contains(result.Shipments,s=>s.Source==b && s.Target==c && s.GoodsMicro>0UL);
        Assert.All(result.Shipments,s=>Assert.True(s.Source==s.Target || rates.ContainsKey((s.Source,s.Target))));
        Assert.Equal(new BigInteger(1_500_000UL),result.Nodes.Aggregate(BigInteger.Zero,(sum,n)=>sum+n.ReceivedMicro));
        foreach(var n in result.Nodes)
        {
            Assert.Equal(new BigInteger(n.Input.SupplyMicro),result.Shipments.Where(s=>s.Source==n.Input.Node)
                .Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GoodsMicro));
            Assert.Equal(new BigInteger(n.ReceivedMicro),result.Shipments.Where(s=>s.Target==n.Input.Node)
                .Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GoodsMicro));
            Assert.Equal(n.Maintenance.BurdenScaled,(BigInteger)Math.Min(n.Input.DemandMicro,n.ReceivedMicro)*
                (n.PriceMicro??0UL)*10_000U);
        }
        var reverse=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,Owner,
            input.Reverse().ToArray(),rates.Reverse().ToDictionary(p=>p.Key,p=>p.Value),100U,6L));
        Assert.Equal(result.Nodes.ToArray(),reverse.Nodes.ToArray());
        Assert.Equal(result.Shipments.ToArray(),reverse.Shipments.ToArray());
        Assert.Equal(result.OperatingResultScaled,reverse.OperatingResultScaled);
        var isolated=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,
            new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>(),100U,6L));
        Assert.All(isolated.Shipments,s=>Assert.Equal(s.Source,s.Target));
        var empty=isolated.Nodes.Single(n=>n.Input.Node==c);
        Assert.Equal(0UL,empty.ReceivedMicro);
        Assert.Null(empty.PriceMicro);
        Assert.Equal(BigInteger.Zero,isolated.FreightScaled);
        var badRates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(a,Node(4UL)),0UL}};
        Assert.Throws<ArgumentException>(()=>SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,badRates,100U,6L));
    }
    [Fact]
    public void SparseMaintenanceMarketDoesNotCreateDemandForAbsentGoods()
    {
        var a=Node(1UL);var b=Node(2UL);var c=Node(3UL);
        var rates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(a,b),0UL},{(a,c),0UL}};
        var input=new[]{new SuefNetworkCommodityNode(a,1_000_000UL,1_000_000UL),
            new SuefNetworkCommodityNode(b,500_000UL,0UL),new SuefNetworkCommodityNode(c,0UL,0UL)};
        var result=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,Owner,input,rates,100U,3L));
        Assert.True(result.Nodes.Single(n=>n.Input.Node==b).ReceivedMicro>0UL);
        var absent=result.Nodes.Single(n=>n.Input.Node==c);
        Assert.Equal(0UL,absent.ReceivedMicro);
        Assert.Null(absent.PriceMicro);
        Assert.Equal(BigInteger.Zero,absent.Maintenance.BurdenScaled);
        Assert.DoesNotContain(result.Shipments,s=>s.Target==c);
        Assert.Equal(3L,result.BuyerChecks);
        Assert.Throws<ArgumentException>(()=>SuefNetworkSequentialMarket.Evaluate(Item,Owner,
            input.Select(n=>n.Node==c?n with {SupplyMicro=1UL}:n).ToArray(),rates,100U,6L));
    }

}
