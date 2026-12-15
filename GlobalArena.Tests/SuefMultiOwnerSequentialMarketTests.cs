using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMultiOwnerSequentialMarketTests
{
    private static PhysicalTacticalTileId Node(ulong id)=>new(new GoldbergParameters(48,0),new StrategicCellId(id));
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly CommodityId Item=new(3U);

    [Fact]
    public void SharedPhysicalMarketUsesOnePriceAndSeparateOwnerAccounting()
    {
        // Arithmetic compatibility with the existing native demand model;
        // not a rule permitting shared territorial occupation.
        var node=Node(1UL);
        var demand=new[]{new SuefOwnerMarketDemand(B,node,1_000_000UL),
            new SuefOwnerMarketDemand(A,node,2_000_000UL)};
        var lots=new[]{new SuefOwnerMarketLot(B,node,900_000UL),
            new SuefOwnerMarketLot(A,node,600_000UL)};
        var taxes=new Dictionary<CivilizationId,uint>{{A,100U},{B,250U}};
        var rates=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>();
        var result=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,rates,taxes,2L));
        Assert.Equal(2,result.Lots);
        Assert.Equal(2L,result.BuyerChecks);
        Assert.Equal(1_000_000UL,result.Receipts.Single(x=>x.Input.Owner==A).ReceivedMicro);
        Assert.Equal(500_000UL,result.Receipts.Single(x=>x.Input.Owner==B).ReceivedMicro);
        Assert.All(result.Receipts,x=>Assert.Equal((ulong?)1_414_213UL,x.PriceMicro));
        Assert.Equal(new[]{B,B,A,A},result.Shipments.Select(s=>s.Seller).ToArray());
        Assert.Equal(new[]{A,B,A,B},result.Shipments.Select(s=>s.Buyer).ToArray());
        Assert.All(result.Shipments,s=>Assert.Equal(BigInteger.Zero,s.FreightScaled));
        foreach(var f in result.Finances)
        {
            var own=result.Shipments.Where(s=>s.Seller==f.Owner).ToArray();
            Assert.Equal(own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled),f.GrossScaled);
            Assert.Equal(f.GrossScaled*taxes[f.Owner]/10_000U,f.TaxScaled);
            Assert.Equal(f.GrossScaled,f.SellerNetScaled+f.TaxScaled);
            Assert.Equal(f.GrossScaled-result.Receipts.Single(x=>x.Input.Owner==f.Owner).Maintenance.BurdenScaled,
                f.OperatingResultScaled);
        }
        Assert.Equal(BigInteger.Zero,result.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled));
        var reversed=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand.Reverse().ToArray(),lots,rates,taxes,2L));
        Assert.Equal(result.Receipts.ToArray(),reversed.Receipts.ToArray());
        Assert.Equal(result.Shipments.ToArray(),reversed.Shipments.ToArray());
    }

    [Fact]
    public void DirectedSellerAccessDoesNotLeakBetweenCivilizations()
    {
        var x=Node(1UL);var y=Node(2UL);
        // Distinct territorial markets: each civilization has its own tile.
        var demand=new[]{new SuefOwnerMarketDemand(A,x,1_000_000UL),
            new SuefOwnerMarketDemand(B,y,2_000_000UL)};
        var lots=new[]{new SuefOwnerMarketLot(A,x,900_000UL),new SuefOwnerMarketLot(B,y,600_000UL)};
        var taxes=new Dictionary<CivilizationId,uint>{{A,100U},{B,100U}};
        var rates=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(A,x,y),100_000UL}};
        Assert.Throws<InvalidOperationException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(Item,demand,lots,rates,taxes,3L));
        var result=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,rates,taxes,4L));
        Assert.Contains(result.Shipments,s=>s.Seller==A && s.Target==y && s.Buyer==B && s.GoodsMicro>0UL);
        Assert.DoesNotContain(result.Shipments,s=>s.Seller==B && s.Target==x);
        Assert.All(result.Shipments.Where(s=>s.Seller==B),s=>Assert.Equal(y,s.Source));
        Assert.Equal(600_000UL,result.Shipments.Where(s=>s.Seller==B)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro)));
        Assert.Single(result.Receipts,s=>s.Input.Node==y);
        Assert.All(result.Shipments,s=>Assert.True(s.SellerNetScaled.Sign>=0));
        Assert.Equal(result.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled),
            result.Shipments.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled-s.FreightScaled)-
            result.Receipts.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.Maintenance.BurdenScaled));
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(Item,
            demand.Append(demand[0]).ToArray(),lots,rates,taxes,4L));
    }

    [Fact]
    public void ExternalTollsAffectAllocationAndTransferToActualBeneficiaries()
    {
        var x=Node(1UL);var y=Node(2UL);
        var c=new CivilizationId(3UL);
        var demand=new[]{new SuefOwnerMarketDemand(A,x,1_000_000UL),
            new SuefOwnerMarketDemand(B,y,2_000_000UL)};
        var lots=new[]{new SuefOwnerMarketLot(A,x,900_000UL),new SuefOwnerMarketLot(B,y,600_000UL)};
        var taxes=new Dictionary<CivilizationId,uint>{{A,100U},{B,100U},{c,0U}};
        var rates=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(A,x,y),100_000UL}};
        var tolls=new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),
            IReadOnlyList<SuefOwnerMarketTollRate>>{
            {(A,x,y),new[]{new SuefOwnerMarketTollRate(B,200_000UL),new SuefOwnerMarketTollRate(c,100_000UL)}}};
        var free=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,rates,taxes,4L));
        var paid=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,rates,taxes,4L,tolls));
        var sameCost=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>
                {{(A,x,y),400_000UL}},taxes,4L));
        var exported=Assert.Single(paid.Shipments,s=>s.Seller==A && s.Target==y);
        Assert.True(exported.GoodsMicro>0UL);
        Assert.True(exported.GoodsMicro<Assert.Single(free.Shipments,s=>s.Seller==A && s.Target==y).GoodsMicro);
        Assert.Equal(sameCost.Receipts.ToArray(),paid.Receipts.ToArray());
        Assert.Equal(sameCost.Shipments.Select(s=>(s.Seller,s.Buyer,s.Source,s.Target,s.GoodsMicro,s.SellerNetScaled)).ToArray(),
            paid.Shipments.Select(s=>(s.Seller,s.Buyer,s.Source,s.Target,s.GoodsMicro,s.SellerNetScaled)).ToArray());
        Assert.Equal((BigInteger)exported.GoodsMicro*100_000UL*5_000U,exported.FreightScaled);
        Assert.Equal((BigInteger)exported.GoodsMicro*300_000UL*5_000U,exported.ExternalTollsScaled);
        var seller=paid.Finances.Single(f=>f.Owner==A);
        var buyer=paid.Finances.Single(f=>f.Owner==B);
        var transit=paid.Finances.Single(f=>f.Owner==c);
        Assert.Equal(exported.ExternalTollsScaled,seller.ExternalTollsPaidScaled);
        Assert.Equal(BigInteger.Zero,seller.TollIncomeScaled);
        Assert.Equal((BigInteger)exported.GoodsMicro*200_000UL*5_000U,buyer.TollIncomeScaled);
        Assert.Equal((BigInteger)exported.GoodsMicro*100_000UL*5_000U,transit.TollIncomeScaled);
        Assert.Equal(transit.TollIncomeScaled,transit.OperatingResultScaled);
        Assert.Equal(exported.ExternalTollsScaled,buyer.TollIncomeScaled+transit.TollIncomeScaled);
        Assert.Equal(sameCost.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled)+exported.ExternalTollsScaled,
            paid.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled));
        Assert.Equal(4L,paid.BuyerChecks);

        // A prohibitive tariff may eliminate the export, not production.
        tolls[(A,x,y)]=new[]{new SuefOwnerMarketTollRate(B,ulong.MaxValue)};
        var blocked=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(
            Item,demand,lots,rates,taxes,4L,tolls));
        Assert.All(blocked.Shipments,s=>Assert.Equal(s.Source,s.Target));
        Assert.All(blocked.Finances,f=>Assert.Equal(BigInteger.Zero,f.TollIncomeScaled));
        tolls[(A,x,y)]=new[]{new SuefOwnerMarketTollRate(A,1UL)};
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(Item,demand,lots,rates,taxes,4L,tolls));
        tolls[(A,x,y)]=new[]{new SuefOwnerMarketTollRate(B,1UL),new SuefOwnerMarketTollRate(B,2UL)};
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(Item,demand,lots,rates,taxes,4L,tolls));
        tolls[(A,x,y)]=new[]{new SuefOwnerMarketTollRate(c,1UL)};
        Assert.Throws<ArgumentException>(()=>SuefMultiOwnerSequentialMarket.Evaluate(Item,demand,lots,
            new Dictionary<(CivilizationId,PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>(),taxes,4L,tolls));
    }

    [Fact]
    public void SingleOwnerReferenceMatchesExistingNetworkAndInactiveOwnerHasZeroFinance()
    {
        var x=Node(1UL);var y=Node(2UL);
        var input=new[]{new SuefNetworkCommodityNode(x,1_000_000UL,900_000UL),
            new SuefNetworkCommodityNode(y,2_000_000UL,600_000UL)};
        var rates=new Dictionary<(PhysicalTacticalTileId,PhysicalTacticalTileId),ulong>{{(x,y),250_000UL},{(y,x),100_000UL}};
        var old=Assert.IsType<SuefNetworkCommodityEstimate>(SuefNetworkSequentialMarket.Evaluate(Item,A,input,rates,100U,4L));
        var result=Assert.IsType<SuefMultiOwnerMarketEstimate>(SuefMultiOwnerSequentialMarket.Evaluate(Item,
            input.Select(n=>new SuefOwnerMarketDemand(A,n.Node,n.DemandMicro)).ToArray(),
            input.Select(n=>new SuefOwnerMarketLot(A,n.Node,n.SupplyMicro)).ToArray(),
            rates.ToDictionary(p=>(A,p.Key.Item1,p.Key.Item2),p=>p.Value),
            new Dictionary<CivilizationId,uint>{{A,100U},{B,100U}},4L));
        foreach(var n in old.Nodes)
        {
            var receipt=result.Receipts.Single(x=>x.Input.Node==n.Input.Node);
            Assert.Equal(n.ReceivedMicro,receipt.ReceivedMicro);
            Assert.Equal(n.PriceMicro,receipt.PriceMicro);
            Assert.Equal(n.Maintenance,receipt.Maintenance);
        }
        Assert.Equal(old.Shipments.Select(s=>(s.Source,s.Target,s.GoodsMicro,s.GrossScaled,s.FreightScaled)).ToArray(),
            result.Shipments.Select(s=>(s.Source,s.Target,s.GoodsMicro,s.GrossScaled,s.FreightScaled)).ToArray());
        Assert.Equal(old.OperatingResultScaled,result.Finances.Single(f=>f.Owner==A).OperatingResultScaled);
        Assert.Equal(BigInteger.Zero,result.Finances.Single(f=>f.Owner==B).OperatingResultScaled);
    }
}
