using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceUnsoldOutputTests
{
    private static readonly CivilizationId Owner=new(1UL);
    private static readonly GoldbergParameters Fine=new(48,0);
    private static readonly CommodityId Wood=new(1U),Food=new(3U);
    private static PhysicalTacticalTileId Tile(ulong id)=>new(Fine,new StrategicCellId(id));
    private static readonly Dictionary<CivilizationId,uint> Taxes=new(){{Owner,100U}};
    private static FoundationCommodityCargoConversionPolicy Cargo()=>new("GA_UNSOLD_TEST",
        new[]{new FoundationCommodityCargoConversion(Wood,1_000_000UL),
            new FoundationCommodityCargoConversion(Food,1_000_000UL)});

    [Fact]
    public void NoBuyersProducesNoReceiptsNoPriceNoCreditsAndNoConsumption()
    {
        var key=new SuefProvinceSupplyKey(new SuefProvinceLocalDomainKey(new StrategicCellId(1UL),Owner,1),Wood);
        var market=SuefProvinceMarketClearing.Clear(1UL,new[]{new SuefProvinceMarketSupply(key,1_000_000UL)},
            Array.Empty<SuefProvinceMarketDemand>(),Array.Empty<SuefProvinceMarketQuote>(),Cargo(),Taxes);
        Assert.Equal(1_000_000UL,Assert.Single(market.Supply).UnsoldMicro);
        Assert.Empty(market.Prices);
        Assert.Empty(market.Receipts);
        var endpoints=new SuefProvinceEndpointPlan(1UL,Array.Empty<SuefProvinceDispatch>(),Array.Empty<SuefProvinceReception>());
        var flow=new SuefProvinceGroundFlowAudit(1UL,Array.Empty<SuefProvinceGroundFlowEdge>(),
            Array.Empty<SuefProvinceGroundFlowSite>(),Array.Empty<SuefProvinceGroundFlowReceipt>());
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(market,endpoints,flow,Taxes));
        var close=SuefProvinceFinancialSettlement.Close(market,endpoints,flow,Taxes,allowUnsoldOutput:true);
        Assert.Empty(close.Producers);
        Assert.Empty(close.Treasuries);
        Assert.Equal(BigInteger.Zero,close.GrossScaled);
        Assert.Equal(BigInteger.Zero,close.FreightScaled);
        Assert.Equal(BigInteger.Zero,close.Consumption.ValueAt(Owner,Tile(1)));
        Assert.Equal(1UL,close.Consumption.SettledCycle);
        Assert.Throws<ArgumentException>(()=>SuefProvinceOutputConservation.Require(
            market with {Supply=new[]{market.Supply[0] with {SoldMicro=1_000_001UL}}}));
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceOutputConservation.Require(
            market with {Supply=new[]{market.Supply[0] with {SoldMicro=1UL}}}));
    }

    [Fact]
    public void ActualGroundPipelineSellsFoodAndLeavesWoodWithoutBuyersUnallocated()
    {
        var demand=new[]{new FoundationPhysicalCommodityDemandLine(Tile(1),Owner,Food,1,1_000_000UL)};
        var food=new FoundationPhysicalSupplyLot(Tile(1),Owner,PhysicalWorkerOccupation.Agriculture,Food,1,1_000_000UL);
        var wood=new FoundationPhysicalSupplyLot(Tile(2),Owner,PhysicalWorkerOccupation.Forestry,Wood,1,800_000UL);
        var market=new FoundationPhysicalCommodityMarketInputs(demand,
            new[]{new FoundationPhysicalCommodityMarketDemand(Tile(1),Food,1,1_000_000UL)},
            new[]{food,wood},new[]{Wood,Food},2,1_000_000UL,1_800_000UL);
        var scope=new SuefProvinceGroundAdmission(Owner,new[]{Tile(1),Tile(2)},
            new[]{new SuefProvinceGroundConnection(Tile(1),Tile(2))});
        var cost=new SuefProvinceGroundCostAdmission(Owner,scope.Land,
            new[]{new SuefProvinceGroundCostLink(Tile(1),Tile(2),
                new PhysicalTacticalEdgeId(Fine,new StrategicEdgeId(1UL)),3UL,3UL,0UL,100UL)});
        var local=SuefProvinceLocalEconomy.Prepare(1UL,market,_=>new StrategicCellId(1UL),new[]{scope});
        var shared=SuefProvinceSharedDemand.Prepare(local);
        var graph=SuefProvinceGroundCorridors.Prepare(local,new[]{cost},sharedDemand:shared);
        var network=SuefProvinceMixedNetwork.Compile(graph.AnchorDomains,graph.PassageQuotes,
            graph.TransitQuotes,graph.GatewayAccess,Array.Empty<SuefProvinceAquaticQuote>());
        var cargo=Cargo();
        var plan=SuefProvinceSharedMarket.Clear(1UL,graph.AccessQuotes,shared.Pools,graph.PoolAccess,
            network,cargo,Taxes,boundedCapacity:true,
            nettedLocalQuotes:graph.CompileNettedLocalQuotes(local,shared),protectZeroCostCapacity:true);
        var sale=Assert.Single(plan.Market.Receipts);
        Assert.Equal(Food,sale.Source.Commodity);
        Assert.Equal(800_000UL,plan.Market.Supply.Single(b=>b.Source.Commodity==Wood).UnsoldMicro);
        Assert.DoesNotContain(plan.Market.Prices,p=>p.Pool.Commodity==Wood);
        var endpoints=SuefProvinceLocalEndpoints.Prepare(local,shared,market,plan.Market,cargo,true);
        Assert.Equal(food,Assert.Single(endpoints.Dispatches).Lot);
        Assert.Equal(Food,Assert.Single(endpoints.Receptions).Member.Pool.Commodity);
        var flow=graph.AuditGroundFlows(plan,endpoints,attributeCollection:true);
        Assert.Empty(flow.Edges);
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,Taxes));
        var close=SuefProvinceFinancialSettlement.Close(plan.Market,endpoints,flow,Taxes,true);
        Assert.Equal(sale.GrossScaled,close.GrossScaled);
        Assert.Equal(BigInteger.Zero,close.FreightScaled);
        Assert.Equal(sale.GrossScaled,Assert.Single(close.Treasuries).TotalScaled);
        Assert.Equal(sale.GrossScaled,close.Consumption.ValueAt(Owner,Tile(1)));
        Assert.Equal(BigInteger.Zero,close.Consumption.ValueAt(Owner,Tile(2)));
        Assert.Equal(food,Assert.Single(close.Producers).Dispatch.Lot);
        // Reject a fabricated extra sold unit even if other item balances
        // could be adjusted to preserve the planet-wide sum.
        var bad=plan.Market with {Supply=plan.Market.Supply.Select(b=>b.Source.Commodity==Wood?
            b with {SoldMicro=1UL}:b with {SoldMicro=b.SoldMicro-1UL}).ToArray()};
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceFinancialSettlement.Close(bad,endpoints,flow,Taxes,true));
    }

    [Fact]
    public void CapacityLimitedPartialSaleRetainsExactRemainderAndRejectsFalsePoolBalance()
    {
        var key=new SuefProvinceSupplyKey(new SuefProvinceLocalDomainKey(new StrategicCellId(1UL),Owner,1),Wood);
        var pool=new SuefProvincePricePoolKey(new StrategicCellId(2UL),1,Wood);
        var market=SuefProvinceMarketClearing.Clear(1UL,new[]{new SuefProvinceMarketSupply(key,2_000_000UL)},
            new[]{new SuefProvinceMarketDemand(pool,1_000_000UL)},
            // Quote is half-money per cargo; at 1% tax, 1.98 implies
            // the minimum viable price is exactly 1, hence capacity = demand.
            new[]{new SuefProvinceMarketQuote(key,pool,1_980_000UL,0UL)},Cargo(),Taxes,
            new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>());
        var balance=Assert.Single(market.Supply);
        Assert.Equal(1_000_000UL,balance.SoldMicro);
        Assert.Equal(1_000_000UL,balance.UnsoldMicro);
        SuefProvinceOutputConservation.Require(market);
        Assert.Throws<InvalidOperationException>(()=>SuefProvinceOutputConservation.Require(
            market with {Prices=new[]{market.Prices[0] with {ReceivedMicro=1_000_001UL}}}));
    }
}
