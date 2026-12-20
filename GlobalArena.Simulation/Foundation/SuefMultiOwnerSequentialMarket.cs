using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefOwnerMarketDemand(CivilizationId Owner,PhysicalTacticalTileId Node,ulong DemandMicro);
internal sealed record SuefOwnerMarketLot(CivilizationId Seller,PhysicalTacticalTileId Source,ulong SupplyMicro);
internal sealed record SuefOwnerMarketReceipt(SuefOwnerMarketDemand Input,ulong ReceivedMicro,
    ulong? PriceMicro,FoundationRealizedMaintenanceReading Maintenance);
// Explicit frozen route tariff rates, in the same half-micro units as freight.
// Each beneficiary is an existing foreign infrastructure owner.
internal sealed record SuefOwnerMarketTollRate(CivilizationId Owner,ulong RateHalfMicro);
internal sealed record SuefOwnerMarketShipment(CivilizationId Seller,CivilizationId Buyer,
    PhysicalTacticalTileId Source,PhysicalTacticalTileId Target,ulong GoodsMicro,ulong RateHalfMicro,
    BigInteger GrossScaled,BigInteger FreightScaled,BigInteger TaxScaled,BigInteger ExternalTollsScaled=default)
{
    internal BigInteger SellerNetScaled=>GrossScaled-FreightScaled-TaxScaled-ExternalTollsScaled;
}
internal sealed record SuefOwnerMarketFinance(CivilizationId Owner,BigInteger GrossScaled,
    BigInteger FreightScaled,BigInteger TaxScaled,BigInteger SellerNetScaled,BigInteger BurdenScaled,
    BigInteger ExternalTollsPaidScaled=default,BigInteger TollIncomeScaled=default)
{
    internal BigInteger OperatingResultScaled=>SellerNetScaled+TaxScaled+TollIncomeScaled-BurdenScaled;
}
internal sealed record SuefMultiOwnerMarketEstimate(CommodityId Item,
    IReadOnlyList<SuefOwnerMarketReceipt> Receipts,IReadOnlyList<SuefOwnerMarketShipment> Shipments,
    IReadOnlyList<SuefOwnerMarketFinance> Finances,int Lots,long BuyerChecks);

// Detached integer-cargo reference with optional explicit foreign toll rates. ONE physical market
// per tile, not per owner. The caller supplies lots in native order; do not
// infer order from owner IDs or merge distinct suppliers. Route quotes are
// seller-specific; a missing nonlocal quote is unavailable. No state writes.
internal static class SuefMultiOwnerSequentialMarket
{
    private const ulong Micro=1_000_000UL;
    private sealed record Buyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    internal static SuefMultiOwnerMarketEstimate? Evaluate(CommodityId item,
        IReadOnlyList<SuefOwnerMarketDemand> demand,IReadOnlyList<SuefOwnerMarketLot> orderedLots,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> rates,
        IReadOnlyDictionary<CivilizationId,uint> taxes,long maxBuyerChecks,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),
            IReadOnlyList<SuefOwnerMarketTollRate>>? tollRates=null,ulong cargoMultiple=1UL)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(orderedLots);
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(taxes);
        if(cargoMultiple==0UL || !item.IsValid || demand.Count==0 || taxes.Count==0 ||
            taxes.Any(p=>!p.Key.IsValid || p.Value>10_000U) ||
            demand.Any(d=>!d.Node.IsValid || !taxes.ContainsKey(d.Owner) || d.DemandMicro==0UL) ||
            demand.Select(d=>(d.Owner,d.Node)).Distinct().Count()!=demand.Count ||
            orderedLots.Any(l=>!taxes.ContainsKey(l.Seller) || l.SupplyMicro==0UL) ||
            orderedLots.Select(l=>(l.Seller,l.Source)).Distinct().Count()!=orderedLots.Count)
            throw new ArgumentException("Require distinct real buyer rows, ordered positive seller lots and explicit taxes.");
        var nodes=demand.Select(d=>d.Node).Distinct().OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
        var ids=nodes.ToHashSet();
        if(nodes.Select(n=>n.FineGoldbergParameters).Distinct().Count()!=1 ||
            orderedLots.Any(l=>!ids.Contains(l.Source)) ||
            rates.Keys.Any(k=>!taxes.ContainsKey(k.Seller) || k.Source==k.Target ||
                !ids.Contains(k.Source) || !ids.Contains(k.Target)))
            throw new ArgumentException("Require physical supply sites with local demand and valid directed seller routes.");
        // Tariffs can only decorate an existing admitted nonlocal route;
        // they cannot create a route, grant rights or invent a beneficiary.
        var tolls=tollRates?.ToDictionary(p=>p.Key,p=>p.Value.ToArray()) ??
            new Dictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),SuefOwnerMarketTollRate[]>();
        if(tolls.Any(p=>!rates.ContainsKey(p.Key) || p.Value.Length==0 ||
            p.Value.Any(t=>t.Owner==p.Key.Seller || !taxes.ContainsKey(t.Owner) || t.RateHalfMicro==0UL) ||
            p.Value.Select(t=>t.Owner).Distinct().Count()!=p.Value.Length))
            throw new ArgumentException("Require positive foreign toll rates for admitted routes and distinct real beneficiaries.");
        var combinedTolls=tolls.ToDictionary(p=>p.Key,p=>p.Value.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.RateHalfMicro));
        long bound=checked((long)orderedLots.Count*nodes.Length);
        if(maxBuyerChecks<bound || maxBuyerChecks<0L)
            throw new InvalidOperationException("Multi-owner buyer-check budget exceeded.");
        var realBuyers=demand.GroupBy(d=>(d.Node,item)).ToDictionary(g=>g.Key,g=>g
            .OrderBy(d=>d.Owner.Value).Select(d=>new FoundationPhysicalCommodityDemandLine(
                d.Node,d.Owner,item,1,d.DemandMicro)).ToArray());
        var shared=nodes.ToDictionary(n=>n,n=>realBuyers[(n,item)].Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var remaining=nodes.ToDictionary(n=>n,n=>orderedLots.Where(l=>l.Source==n)
            .Aggregate(0UL,(sum,l)=>checked(sum+l.SupplyMicro)));
        var delivered=nodes.ToDictionary(n=>n,_=>0UL);
        var caps=nodes.ToDictionary(n=>n,_=>ulong.MaxValue);
        var allocated=new List<(SuefOwnerMarketLot Lot,PhysicalTacticalTileId Target,CivilizationId Buyer,ulong Goods,ulong Rate)>();
        long checks=0;
        foreach(var lot in orderedLots)
        {
            remaining[lot.Source]-=lot.SupplyMicro;
            var buyers=new List<Buyer>();
            var targets=new List<(PhysicalTacticalTileId Node,ulong Rate)>();
            uint tax=taxes[lot.Seller];
            foreach(var target in nodes)
            {
                checks++;
                ulong rate=0UL;
                if(lot.Source!=target && !rates.TryGetValue((lot.Seller,lot.Source,target),out rate))continue;
                BigInteger cost=(BigInteger)Micro*cargoMultiple*((BigInteger)rate+combinedTolls.GetValueOrDefault((lot.Seller,lot.Source,target)));
                ulong cap=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    shared[target],cost,tax,scoreScaleMultiplier:2U));
                ulong available=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                    cap,delivered[target],remaining[target]);
                if(available==0UL)continue;
                buyers.Add(new(new(target,realBuyers[(target,item)][0].Owner,item,1,shared[target]),
                    (BigInteger)FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit*Micro*2,
                    cost,delivered[target],1UL,available));
                targets.Add((target,rate));
            }
            if(buyers.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.MaximumAdditionalGoodsMicro)<lot.SupplyMicro)return null;
            var quantities=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,lot.SupplyMicro);
            for(int i=0;i<buyers.Count;i++)
            {
                ulong goods=quantities[i];
                if(goods==0UL)continue;
                var (target,rate)=targets[i];
                delivered[target]=checked(delivered[target]+goods);
                caps[target]=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    shared[target],buyers[i].CostScaled,tax,scoreScaleMultiplier:2U));
                if(delivered[target]>caps[target] || remaining[target]>caps[target]-delivered[target])
                    throw new InvalidOperationException("Shared market exceeded native safe capacity.");
                foreach(var share in FoundationPhysicalMarginalMarketDistributor.AttributeRealBuyers(
                    realBuyers,target,item,goods,1UL))
                    if(share.GoodsMicro>0UL)allocated.Add((lot,target,share.Owner,share.GoodsMicro,rate));
            }
        }
        var prices=nodes.ToDictionary(n=>n,n=>delivered[n]==0UL?(ulong?)null:checked((ulong)
            FoundationInfrastructureCapitalResponse.IntegerSquareRoot((BigInteger)shared[n]*Micro*Micro/delivered[n])));
        var tollIncome=taxes.Keys.ToDictionary(o=>o,_=>BigInteger.Zero);
        var shipments=allocated.Select(s=>
        {
            var baseGross=(BigInteger)s.Goods*prices[s.Target]!.Value;
            var freight=(BigInteger)s.Goods*s.Rate*cargoMultiple*5_000U;
            BigInteger paid=BigInteger.Zero;
            if(tolls.TryGetValue((s.Lot.Seller,s.Lot.Source,s.Target),out var beneficiaries))
                foreach(var beneficiary in beneficiaries)
                {
                    var credit=(BigInteger)s.Goods*beneficiary.RateHalfMicro*cargoMultiple*5_000U;
                    tollIncome[beneficiary.Owner]+=credit;
                    paid+=credit;
                }
            var line=new SuefOwnerMarketShipment(s.Lot.Seller,s.Buyer,s.Lot.Source,s.Target,s.Goods,s.Rate,
                baseGross*10_000U,freight,baseGross*taxes[s.Lot.Seller],paid);
            if(line.SellerNetScaled.Sign<0)throw new InvalidOperationException("Final price safety breached.");
            return line;
        }).ToArray();
        var receipts=demand.OrderBy(d=>d.Node.FineStrategicCellId.Value).ThenBy(d=>d.Owner.Value).Select(d=>
        {
            ulong received=shipments.Where(s=>s.Buyer==d.Owner && s.Target==d.Node)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.GoodsMicro));
            return new SuefOwnerMarketReceipt(d,received,prices[d.Node],
                FoundationRealizedMaintenance.Evaluate(d.DemandMicro,received,prices[d.Node]));
        }).ToArray();
        foreach(var lot in orderedLots)
            if(shipments.Where(s=>s.Seller==lot.Seller && s.Source==lot.Source)
                .Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GoodsMicro)!=lot.SupplyMicro)
                throw new InvalidOperationException("Seller lot conservation failed.");
        foreach(var n in nodes)
            if(receipts.Where(r=>r.Input.Node==n).Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ReceivedMicro)!=delivered[n])
                throw new InvalidOperationException("Shared market receipt conservation failed.");
        var finances=taxes.Keys.OrderBy(c=>c.Value).Select(owner=>
        {
            var own=shipments.Where(s=>s.Seller==owner).ToArray();
            return new SuefOwnerMarketFinance(owner,
                own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled),
                own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.FreightScaled),
                own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.TaxScaled),
                own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.SellerNetScaled),
                receipts.Where(r=>r.Input.Owner==owner).Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Maintenance.BurdenScaled),
                own.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.ExternalTollsScaled),tollIncome[owner]);
        }).ToArray();
        if(finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.ExternalTollsPaidScaled)!=
            finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.TollIncomeScaled) ||
            finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled)!=
            finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.GrossScaled-f.FreightScaled-f.BurdenScaled))
            throw new InvalidOperationException("External tolls must reconcile as exact transfers between owners.");
        if(checks!=bound)throw new InvalidOperationException("Shared market buyer-check count mismatch.");
        return new(item,Array.AsReadOnly(receipts),Array.AsReadOnly(shipments),
            Array.AsReadOnly(finances),orderedLots.Count,checks);
    }
}
