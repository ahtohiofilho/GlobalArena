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
}
