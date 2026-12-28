using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefProvinceMarketClearingTests
{
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly CommodityId Food=new(1U),Wood=new(2U);
    private static SuefProvinceLocalDomainKey Domain(ulong province,CivilizationId owner)=>new(new StrategicCellId(province),owner,1);
    private static SuefProvincePricePoolKey Pool(ulong province,CommodityId item)=>new(new StrategicCellId(province),1,item);
    private static FoundationCommodityCargoConversionPolicy Cargo()=>new("GA_PROVINCE_TEST",
        new[]{new FoundationCommodityCargoConversion(Food,2_000_000UL),
            new FoundationCommodityCargoConversion(Wood,1_500_000UL)});
    private static Dictionary<CivilizationId,uint> Taxes()=>new(){{A,0U},{B,1000U}};

    [Fact]
    public void TwoAdmittedOwnersShareOnePricePoolAndUnsoldGoodsRemainExplicit()
    {
        var a=new SuefProvinceSupplyKey(Domain(1,A),Food);
        var b=new SuefProvinceSupplyKey(Domain(2,B),Food);
        var wood=new SuefProvinceSupplyKey(Domain(2,B),Wood);
        var target=Pool(3,Food);var unserved=Pool(4,Food);
        var sources=new[]{new SuefProvinceMarketSupply(a,1_000_000UL),
            new SuefProvinceMarketSupply(b,1_000_000UL),new SuefProvinceMarketSupply(wood,200UL)};
        var demand=new[]{new SuefProvinceMarketDemand(target,1_000_000UL),new SuefProvinceMarketDemand(unserved,1_000_000UL)};
        var quotes=new[]{new SuefProvinceMarketQuote(a,target,0,0),
            new SuefProvinceMarketQuote(b,target,100_000,20_000)};
        var result=SuefProvinceMarketClearing.Clear(1UL,sources,demand,quotes,Cargo(),Taxes());
        Assert.Equal(2,result.Receipts.Count);
        Assert.All(result.Receipts,s=>
        {
            Assert.Equal(target,s.Target);Assert.Equal(707106UL,s.PriceMicro);
            Assert.Equal(1_000_000UL,s.GoodsMicro);Assert.Equal(2_000_000UL,s.CargoMicro);
            Assert.Equal(s.GrossScaled,s.FreightScaled+s.TollScaled+s.TaxScaled+s.NetScaled);
            Assert.True(s.NetScaled>=0);
        });
        var foreign=result.Receipts.Single(s=>s.Source==b);
        Assert.Equal(new BigInteger(1_000_000_000_000_000L),foreign.FreightScaled);
        Assert.Equal(new BigInteger(200_000_000_000_000L),foreign.TollScaled);
        Assert.Equal(2_000_000UL,result.Prices.Single(p=>p.Pool==target).ReceivedMicro);
        Assert.Null(result.Prices.Single(p=>p.Pool==unserved).PriceMicro);
        Assert.Equal(200UL,result.Supply.Single(s=>s.Source==wood).UnsoldMicro);
        var repeat=SuefProvinceMarketClearing.Clear(1UL,sources.Reverse(),demand.Reverse(),quotes.Reverse(),Cargo(),Taxes());
        Assert.Equal(result.Receipts.ToArray(),repeat.Receipts.ToArray());
        Assert.Equal(result.Prices.ToArray(),repeat.Prices.ToArray());
        Assert.Equal(result.Supply.ToArray(),repeat.Supply.ToArray());
        Assert.Throws<ArgumentException>(()=>SuefProvinceMarketClearing.Clear(1UL,sources,demand,
            quotes.Append(quotes[0]),Cargo(),Taxes()));
    }

    [Fact]
    public void AggregateLotSplitsByUniversalMarginalCurveWithExactCargoQuanta()
    {
        var source=new SuefProvinceSupplyKey(Domain(1,A),Wood);
        var a=Pool(2,Wood);var b=Pool(3,Wood);
        var sources=new[]{new SuefProvinceMarketSupply(source,4_000_000UL)};
        var demands=new[]{new SuefProvinceMarketDemand(a,2_000_000UL),new SuefProvinceMarketDemand(b,2_000_000UL)};
        var quotes=new[]{new SuefProvinceMarketQuote(source,a,0,0),new SuefProvinceMarketQuote(source,b,0,0)};
        var result=SuefProvinceMarketClearing.Clear(2UL,sources,demands,quotes,Cargo(),Taxes());
        Assert.Equal(2,result.Receipts.Count);
        Assert.All(result.Receipts,s=>
        {
            Assert.Equal(2_000_000UL,s.GoodsMicro);Assert.Equal(3_000_000UL,s.CargoMicro);
            Assert.Equal(1_000_000UL,s.PriceMicro);Assert.Equal(s.GrossScaled,s.NetScaled);
        });
        Assert.Equal(0UL,Assert.Single(result.Supply).UnsoldMicro);
        var expensive=quotes.Select(q=>q with {PhysicalHalfMicro=10_000_000});
        var blocked=SuefProvinceMarketClearing.Clear(2UL,sources,demands,expensive,Cargo(),Taxes());
        Assert.Empty(blocked.Receipts);Assert.Equal(4_000_000UL,Assert.Single(blocked.Supply).UnsoldMicro);
        Assert.All(blocked.Prices,p=>Assert.Null(p.PriceMicro));
        Assert.Throws<ArgumentException>(()=>SuefProvinceMarketClearing.Clear(2UL,
            new[]{sources[0] with {ProducedMicro=3UL}},demands,quotes,Cargo(),Taxes()));
    }

    [Fact]
    public void BoundedCapacityProtectsFeasibleLocalOutletWithoutForcingLocalCommerce()
    {
        var a=new SuefProvinceSupplyKey(Domain(1,A),Food);
        var b=new SuefProvinceSupplyKey(Domain(2,B),Food);
        var p=Pool(1,Food);var q=Pool(2,Food);
        var sources=new[]{new SuefProvinceMarketSupply(a,1_000_000UL),new SuefProvinceMarketSupply(b,1_000_000UL)};
        var demands=new[]{new SuefProvinceMarketDemand(p,250_000UL),new SuefProvinceMarketDemand(q,1_000_000UL)};
        // B's rate and tax imply a minimum viable price of exactly 1e6
        // and a total destination capacity of 1e6 goods.
        var quotes=new[]{new SuefProvinceMarketQuote(a,p,0,0),new SuefProvinceMarketQuote(a,q,0,0),
            new SuefProvinceMarketQuote(b,q,900_000,0)};
        var none=new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>();
        var local=new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>{(a,p),(b,q)};
        var control=SuefProvinceMarketClearing.Clear(1UL,sources,demands,quotes,Cargo(),Taxes());
        Assert.Equal(1_000_000UL,control.Supply.Single(s=>s.Source==b).UnsoldMicro);
        var unprotected=SuefProvinceMarketClearing.Clear(1UL,sources,demands,quotes,Cargo(),Taxes(),none);
        Assert.True(unprotected.Supply.Single(s=>s.Source==b).UnsoldMicro>0UL);
        var result=SuefProvinceMarketClearing.Clear(1UL,sources,demands,quotes,Cargo(),Taxes(),local);
        Assert.All(result.Supply,s=>Assert.Equal(0UL,s.UnsoldMicro));
        Assert.Equal(p,result.Receipts.Single(s=>s.Source==a).Target);
        Assert.Equal(q,result.Receipts.Single(s=>s.Source==b).Target);
        Assert.Equal(BigInteger.Zero,result.Receipts.Single(s=>s.Source==b).NetScaled);
        var repeat=SuefProvinceMarketClearing.Clear(1UL,sources.Reverse(),demands.Reverse(),quotes.Reverse(),Cargo(),Taxes(),local);
        Assert.Equal(result.Receipts.ToArray(),repeat.Receipts.ToArray());
        // A reservation does not require its source to sell locally:
        // both quotes are zero cost, but the other market has all the
        // larger demand and is selected for the bulk of this source.
        var optional=SuefProvinceMarketClearing.Clear(1UL,new[]{sources[0]},demands,
            quotes.Where(x=>x.Source==a),Cargo(),Taxes(),
            new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>{(a,p)});
        Assert.True(optional.Receipts.Single(s=>s.Target==q).GoodsMicro>
            optional.Receipts.Single(s=>s.Target==p).GoodsMicro);
        Console.WriteLine("GA_PROVINCE_ECON07E3_RESERVE_PASS full_sale=true voluntary=true");
    }

    [Fact]
    public void BoundedCapacityLocksAcceptedCostAndExposesUnavoidableResidual()
    {
        var a=new SuefProvinceSupplyKey(Domain(1,A),Food);
        var b=new SuefProvinceSupplyKey(Domain(2,B),Food);
        var p=Pool(3,Food);
        var sources=new[]{new SuefProvinceMarketSupply(a,1_000_000UL),new SuefProvinceMarketSupply(b,1_000_000UL)};
        var demand=new[]{new SuefProvinceMarketDemand(p,1_000_000UL)};
        var quotes=new[]{new SuefProvinceMarketQuote(a,p,1_000_000,0),new SuefProvinceMarketQuote(b,p,0,0)};
        var bounded=new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>();
        var result=SuefProvinceMarketClearing.Clear(1UL,sources,demand,quotes,Cargo(),Taxes(),bounded);
        var sale=Assert.Single(result.Receipts);
        Assert.Equal(a,sale.Source);Assert.Equal(1_000_000UL,sale.GoodsMicro);Assert.Equal(BigInteger.Zero,sale.NetScaled);
        Assert.Equal(1_000_000UL,result.Supply.Single(s=>s.Source==b).UnsoldMicro);
        var partial=SuefProvinceMarketClearing.Clear(1UL,new[]{sources[0] with {ProducedMicro=2_000_000UL}},
            demand,new[]{quotes[0]},Cargo(),Taxes(),bounded);
        Assert.Equal(1_000_000UL,Assert.Single(partial.Receipts).GoodsMicro);
        Assert.Equal(1_000_000UL,Assert.Single(partial.Supply).UnsoldMicro);
        Assert.Throws<ArgumentException>(()=>SuefProvinceMarketClearing.Clear(1UL,sources,demand,quotes,Cargo(),Taxes(),
            new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>{(a,p)}));
        Console.WriteLine("GA_PROVINCE_ECON07E3_CAP_PASS locked=true partial_visible=true");
    }

    [Fact]
    public void SharedBoundedCompilerDefaultsToOpenCompetitionAndCompensatesAtCommonPrice()
    {
        var a=Domain(1,A);var remote=Domain(2,A);var b=Domain(2,B);
        var key=new SuefProvinceGroundCorridorKey(a,remote);
        var zero=new SuefProvinceGroundLegQuote(0,0,null);
        var network=SuefProvinceMixedNetwork.Compile(new[]{a,remote,b},
            new[]{new SuefProvinceGroundPassageQuote(key,zero,new SuefProvinceGroundLegQuote(1,0,100UL),zero)},
            Array.Empty<SuefProvinceGroundTransitQuote>(),Array.Empty<SuefProvinceGatewayAccessQuote>(),
            Array.Empty<SuefProvinceAquaticQuote>());
        var p=Pool(1,Food);var q=Pool(2,Food);
        var supply=new[]{
            new SuefProvinceGroundAccessQuote(a,Food,1_000_000UL,0,0,0,0,0),
            new SuefProvinceGroundAccessQuote(b,Food,1_000_000UL,0,900_000_000_000L,0,0,0)};
        var demand=new[]{new SuefProvinceMarketDemand(p,250_000UL),new SuefProvinceMarketDemand(q,1_000_000UL)};
        var access=new[]{new SuefProvincePoolAccessQuote(p,a,250_000UL,0,0),
            new SuefProvincePoolAccessQuote(q,remote,1_000_000UL,0,0),
            new SuefProvincePoolAccessQuote(q,b,1_000_000UL,0,0)};
        IReadOnlyList<SuefProvinceMarketQuote>? quotes=null;
        var open=SuefProvinceSharedMarket.Clear(1UL,supply,demand,access,network,Cargo(),Taxes(),
            inspectQuotes:x=>quotes=x,boundedCapacity:true);
        var direct=SuefProvinceMarketClearing.Clear(1UL,supply.Select(x=>new SuefProvinceMarketSupply(
            new(x.Domain,x.Commodity),x.ProducedMicro)),demand,quotes!,Cargo(),Taxes(),
            new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>());
        Assert.Equal(direct.Receipts.ToArray(),open.Market.Receipts.ToArray());
        Assert.Equal(direct.Supply.ToArray(),open.Market.Supply.ToArray());
        var reserved=SuefProvinceSharedMarket.Clear(1UL,supply,demand,access,network,Cargo(),Taxes(),
            boundedCapacity:true,reserveLocal:true);
        Assert.All(reserved.Market.Supply,x=>Assert.Equal(0UL,x.UnsoldMicro));
        Assert.True(open.Market.Supply.Single(x=>x.Source.Domain==b).UnsoldMicro>0UL);
        Assert.True(open.Market.Receipts.Single(x=>x.Source.Domain==a&&x.Target==q).GoodsMicro>0UL);
        var common=open.Market.Receipts.Where(x=>x.Target==q).ToArray();
        Assert.Equal(2,common.Length);
        Assert.All(common,x=>Assert.Equal(1_000_000UL,x.PriceMicro));
        Assert.All(open.Market.Receipts,x=>Assert.Equal(x.GrossScaled,
            x.FreightScaled+x.TollScaled+x.TaxScaled+x.NetScaled));
        Assert.Equal(open.CoarseSearches,reserved.CoarseSearches);
        Assert.Throws<ArgumentException>(()=>SuefProvinceSharedMarket.Clear(1UL,supply,demand,access,
            network,Cargo(),Taxes(),reserveLocal:true));
        Console.WriteLine("GA_PROVINCE_ECON07E4_OPEN_PASS no_local_preference=true common_price=true residual_visible=true");
    }

    [Fact]
    public void DomesticCompilerRoutesOncePerProductiveDomainAcrossCommodities()
    {
        var a=Domain(1,A);var b=Domain(2,A);var c=Domain(3,B);
        var ab=new SuefProvinceGroundCorridorKey(a,b);
        var zero=new SuefProvinceGroundLegQuote(0,0,null);var crossing=new SuefProvinceGroundLegQuote(10_000,0,100UL);
        var network=SuefProvinceMixedNetwork.Compile(new[]{a,b,c},
            new[]{new SuefProvinceGroundPassageQuote(ab,zero,crossing,zero)},Array.Empty<SuefProvinceGroundTransitQuote>(),
            Array.Empty<SuefProvinceGatewayAccessQuote>(),Array.Empty<SuefProvinceAquaticQuote>());
        var rows=new[]{
            new SuefProvinceGroundAccessQuote(a,Food,100UL,0,100_000,0,0,0),
            new SuefProvinceGroundAccessQuote(a,Wood,200UL,0,0,0,0,0),
            new SuefProvinceGroundAccessQuote(b,Food,0,100UL,0,0,200_000,0),
            new SuefProvinceGroundAccessQuote(b,Wood,0,200UL,0,0,0,0),
            new SuefProvinceGroundAccessQuote(c,Food,0,100UL,0,0,0,0)};
        var result=SuefProvinceDomesticMarket.Clear(1UL,rows,network,Cargo(),Taxes());
        Assert.Equal(1,result.CoarseSearches);Assert.Equal(2,result.AdmittedQuotes);
        Assert.Equal(2,result.Market.Receipts.Count);
        Assert.All(result.Market.Supply,s=>Assert.Equal(0UL,s.UnsoldMicro));
        var food=result.Market.Receipts.Single(s=>s.Source.Commodity==Food);
        Assert.Equal(new BigInteger(13_000L)*200*5000,food.FreightScaled);
        Assert.Equal(b.Province,food.Target.Province);
        Assert.Null(result.Market.Prices.Single(p=>p.Pool.Province==c.Province).PriceMicro);
        Console.WriteLine($"GA_PROVINCE_ECON07C1_SYNTHETIC_PASS searches={result.CoarseSearches} quotes={result.AdmittedQuotes} sales={result.Market.Receipts.Count} scalar_market=true");
    }

    [Fact]
    public void ZeroCostFeasibilityGuardPreventsEarlierCostlySaleFromBlockingPendingSupply()
    {
        var a=new SuefProvinceSupplyKey(Domain(1,A),Food);
        var b=new SuefProvinceSupplyKey(Domain(2,B),Food);
        // Neither outlet has the same province as either producer.
        // Feasibility is based only on rates, not geographic identity.
        var p=Pool(3,Food);var q=Pool(4,Food);
        var supply=new[]{new SuefProvinceMarketSupply(a,1_000_000UL),
            new SuefProvinceMarketSupply(b,1_000_000UL)};
        var demand=new[]{new SuefProvinceMarketDemand(p,1_000_000UL),
            new SuefProvinceMarketDemand(q,10_000UL)};
        var quotes=new[]{new SuefProvinceMarketQuote(a,p,1_000_000,0),
            new SuefProvinceMarketQuote(a,q,0,0),new SuefProvinceMarketQuote(b,p,0,0)};
        var open=new HashSet<(SuefProvinceSupplyKey,SuefProvincePricePoolKey)>();
        var original=SuefProvinceMarketClearing.Clear(1UL,supply,demand,quotes,Cargo(),Taxes(),open);
        Assert.True(original.Supply.Single(s=>s.Source==b).UnsoldMicro>0UL);
        var guarded=SuefProvinceMarketClearing.Clear(1UL,supply,demand,quotes,Cargo(),Taxes(),open,protectZeroCostCapacity:true);
        Assert.All(guarded.Supply,s=>Assert.Equal(0UL,s.UnsoldMicro));
        Assert.Equal(q,guarded.Receipts.Single(r=>r.Source==a).Target);
        Assert.Equal(p,guarded.Receipts.Single(r=>r.Source==b).Target);
        Assert.All(guarded.Receipts,r=>Assert.Equal(r.GrossScaled,r.FreightScaled+r.TollScaled+r.TaxScaled+r.NetScaled));
        var replay=SuefProvinceMarketClearing.Clear(1UL,supply.Reverse(),demand.Reverse(),quotes.Reverse(),Cargo(),Taxes(),open,protectZeroCostCapacity:true);
        Assert.Equal(guarded.Receipts.ToArray(),replay.Receipts.ToArray());
        // No forced allocation: even a reserved zero-cost outlet can
        // remain unused if the source has a more attractive alternative.
        var voluntary=SuefProvinceMarketClearing.Clear(1UL,new[]{supply[0]},
            new[]{new SuefProvinceMarketDemand(p,1UL),new SuefProvinceMarketDemand(q,1_000_000UL)},
            new[]{new SuefProvinceMarketQuote(a,p,0,0),new SuefProvinceMarketQuote(a,q,0,0)},
            Cargo(),Taxes(),open,protectZeroCostCapacity:true);
        Assert.True(voluntary.Receipts.Single(r=>r.Target==q).GoodsMicro>voluntary.Receipts.Where(r=>r.Target==p).Sum(r=>(decimal)r.GoodsMicro));
        // No imaginary outlet when joint full sale is impossible.
        var impossible=SuefProvinceMarketClearing.Clear(1UL,supply,demand.Where(d=>d.Key==p),
            quotes.Where(r=>r.Target==p),Cargo(),Taxes(),open,protectZeroCostCapacity:true);
        Assert.Equal(1_000_000UL,impossible.Supply.Single(s=>s.Source==a).UnsoldMicro);
        Assert.Equal(0UL,impossible.Supply.Single(s=>s.Source==b).UnsoldMicro);
        Assert.Throws<ArgumentException>(()=>SuefProvinceMarketClearing.Clear(1UL,supply,demand,quotes,Cargo(),Taxes(),
            protectZeroCostCapacity:true));
        Console.WriteLine("GA_PROVINCE_ECON07F1_ZERO_CAPACITY_PASS nongeographic=true voluntary=true impossible_visible=true");
    }
}
