using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCargoForecastTests
{
    private static PhysicalTacticalTileId Node(ulong id)=>new(new GoldbergParameters(48,0),new StrategicCellId(id));
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(4UL)]
    public void EveryBoundedMarketUsesCargoInAllocationAndFreight(ulong load)
    {
        var item=new CommodityId(2U);
        var owner=new CivilizationId(1UL);
        var a=Node(1);var b=Node(2);
        const ulong rate=50_001UL;
        var input=new SuefTwoNodeCommodityInput(item,1_000_000UL,1_000_000UL,2_000_001UL,0UL);
        var optimum=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeCommodityEstimator.Evaluate(input,rate,100U,load));
        Assert.Equal(SuefTwoNodeCommodityEstimator.Evaluate(input,rate*load,100U),optimum);
        var sequential=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeSequentialMarket.Evaluate(input,owner,a,b,rate,100U,load));
        Assert.Equal(SuefTwoNodeSequentialMarket.Evaluate(input,owner,a,b,rate*load,100U),sequential);
        Assert.Equal(input.OriginSupplyMicro,sequential.OriginReceivedMicro+sequential.DestinationReceivedMicro);
        Assert.True(sequential.OriginToDestinationMicro>0UL);
        Assert.Equal((BigInteger)sequential.OriginToDestinationMicro*load*rate*5_000U,sequential.FreightScaled);
        var nodes=new[]{new SuefNetworkCommodityNode(a,input.OriginDemandMicro,input.OriginSupplyMicro),
            new SuefNetworkCommodityNode(b,input.DestinationDemandMicro,input.DestinationSupplyMicro)};
        var rates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(a,b),rate}};
        var network=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(item,owner,nodes,rates,100U,2L,load));
        var shipment=Assert.Single(network.Shipments,s=>s.Source==a&&s.Target==b);
        Assert.Equal(sequential.OriginToDestinationMicro,shipment.GoodsMicro);
        Assert.Equal(rate,shipment.RateHalfMicro);
        Assert.Equal(sequential.FreightScaled,shipment.FreightScaled);
        Assert.Equal(SuefAdjacentAllocationShadow.Adjust(1_000_000UL,sequential,false,rate*load),
            SuefAdjacentAllocationShadow.Adjust(1_000_000UL,sequential,false,rate,load));
    }

    [Fact]
    public void MultiOwnerCargoScalesTollsAndFreightWithoutChangingPhysicalQuotes()
    {
        var item=new CommodityId(2U);var owner=new CivilizationId(1UL);var buyer=new CivilizationId(2UL);
        var a=Node(1);var b=Node(2);
        const ulong rate=50_001UL,toll=25_003UL,load=4UL;
        var demand=new[]{new SuefOwnerMarketDemand(owner,a,1_000_000UL),new SuefOwnerMarketDemand(buyer,b,2_000_000UL)};
        var lots=new[]{new SuefOwnerMarketLot(owner,a,2_000_001UL)};
        var taxes=new Dictionary<CivilizationId,uint>{{owner,100U},{buyer,100U}};
        var rates=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(owner,a,b),rate}};
        var tolls=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),IReadOnlyList<SuefOwnerMarketTollRate>>
            {{(owner,a,b),new[]{new SuefOwnerMarketTollRate(buyer,toll)}}};
        var result=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(item,demand,lots,rates,taxes,2L,tolls,load));
        var line=Assert.Single(result.Shipments,s=>s.Source==a&&s.Target==b);
        Assert.Equal(rate,line.RateHalfMicro);
        Assert.Equal((BigInteger)line.GoodsMicro*load*rate*5_000U,line.FreightScaled);
        Assert.Equal((BigInteger)line.GoodsMicro*load*toll*5_000U,line.ExternalTollsScaled);
        Assert.Equal(line.ExternalTollsScaled,result.Finances.Single(f=>f.Owner==buyer).TollIncomeScaled);
        Assert.Equal(lots[0].SupplyMicro,result.Shipments.Aggregate(0UL,(sum,s)=>sum+s.GoodsMicro));
        var neutral=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(item,demand,lots,rates,taxes,2L,tolls));
        Assert.True(line.GoodsMicro<Assert.Single(neutral.Shipments,s=>s.Source==a&&s.Target==b).GoodsMicro);
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(item,demand,lots,rates,taxes,2L,tolls,0UL));
    }
}
