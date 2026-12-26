using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Optional experiment: productive output = existing output * (1+B*A).
// A is actual delivered/requested at the same owner/site. Industrial
// claims share the site's actual receipt proportionally, as maintenance
// already does. No power means unchanged primitive output. B is explicit,
// not a new default. Preserve exact integer owner/site output and work.
internal static class SuefElectricalProductivity
{
    internal static (FoundationTemporalEconomicTurnInputs Calendar,FoundationPhysicalCommodityMarketInputs Market)
        Project(FoundationTemporalEconomicTurnInputs baseline,FoundationPhysicalCommodityMarketInputs market,
            FoundationElectricalBalance grid,uint maximumBonusMicro)
    {
        if(maximumBonusMicro==0U)throw new ArgumentOutOfRangeException(nameof(maximumBonusMicro));
        var receipts=grid.Demand.ToDictionary(r=>r.Demand.Site);
        var rows=baseline.Production.ToArray();
        var pools=Enumerable.Range(0,rows.Length).GroupBy(i=>(rows[i].Node,rows[i].Owner,rows[i].Commodity,rows[i].SliceOccupation));
        foreach(var group in pools)
        {
            if(!receipts.TryGetValue(new(group.Key.Owner,group.Key.Node),out var receipt)||receipt.DeliveredMicro==0UL)
                continue;
            if(receipt.DeliveredMicro>receipt.Demand.RequestedMicro)
                throw new InvalidOperationException("Invalid electrical productivity receipt.");
            BigInteger d=(BigInteger)receipt.Demand.RequestedMicro*1_000_000UL;
            BigInteger numerator=(BigInteger)receipt.DeliveredMicro*maximumBonusMicro;
            var shares=group.Select(i=>
            {
                var extra=BigInteger.DivRem(rows[i].ProducedMicro*numerator,d,out var remainder);
                return (Index:i,Extra:extra,Remainder:remainder);
            }).OrderByDescending(x=>x.Remainder).ThenBy(x=>rows[x.Index].Worker.Value).ToArray();
            var residual=shares.Aggregate(BigInteger.Zero,(sum,x)=>sum+x.Remainder)/d;
            for(int i=0;i<shares.Length;i++)
            {
                var share=shares[i];
                rows[share.Index]=rows[share.Index] with {ProducedMicro=checked(rows[share.Index].ProducedMicro+
                    (ulong)(share.Extra+(i<residual?BigInteger.One:BigInteger.Zero)))};
            }
        }
        if(rows.SequenceEqual(baseline.Production))return (baseline,market);
        var output=new FoundationTemporalEconomicTurnInputs(baseline.Presence,baseline.Slices.ToArray(),rows,baseline.EffectiveOccupations);
        var totals=rows.Where(p=>p.ProducedMicro>0UL).GroupBy(p=>(p.Node,p.Owner,p.Commodity,p.SliceOccupation))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,p)=>checked(sum+p.ProducedMicro)));
        // Positive source identities cannot change: the bonus cannot make
        // zero base output positive. Retain every admitted market demand.
        var lots=market.SupplyLots.Select(l=>l with {
            CapacityMicroPerTurn=totals[(l.Tile,l.Owner,l.Commodity,(PhysicalWorkerOccupation?)l.Occupation)]}).ToArray();
        if(lots.Length!=totals.Count||lots.Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn))!=output.TotalProductionMicro)
            throw new InvalidOperationException("Electrical productivity must reconcile exact native supply.");
        return (output,new FoundationPhysicalCommodityMarketInputs(market.DemandByCivilization.ToArray(),market.MarketDemand.ToArray(),
            lots,market.Commodities,market.DistinctWorkers,market.TotalCommodityDemandMicro,output.TotalProductionMicro));
    }
}
