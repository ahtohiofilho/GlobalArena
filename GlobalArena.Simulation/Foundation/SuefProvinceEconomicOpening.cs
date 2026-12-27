using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Boundary data only. Neither market identity nor quantity carries a fine
// tile, worker, path, world reference or callback into the physical model.
// Owner is retained for attribution and future access rules; this does NOT
// prescribe separate prices by owner in a shared geographical province.
internal readonly record struct SuefProvinceCommodityKey(
    StrategicCellId Province,CivilizationId Owner,CommodityId Commodity);

internal sealed record SuefProvinceCommodityOpening(
    SuefProvinceCommodityKey Key,ulong ProducedMicro,ulong DemandMicro);

// Gross turn quantities, NOT export offers or import orders. In particular,
// do not net supply against demand before specifying local market clearing.
// Only nonempty rows participate; transit geography is a separate contract.
internal sealed class SuefProvinceEconomicOpening
{
    internal ulong SourceCycle {get;}
    internal IReadOnlyList<SuefProvinceCommodityOpening> Rows {get;}
    internal IReadOnlyList<CommodityId> Commodities {get;}

    internal SuefProvinceEconomicOpening(ulong sourceCycle,
        IEnumerable<CommodityId> commodities,IEnumerable<SuefProvinceCommodityOpening> rows)
    {
        var items=commodities.OrderBy(c=>c.Value).ToArray();
        var ordered=rows.OrderBy(r=>r.Key.Province.Value).ThenBy(r=>r.Key.Owner.Value)
            .ThenBy(r=>r.Key.Commodity.Value).ToArray();
        if(sourceCycle==0UL||items.Length==0||items.Any(c=>!c.IsValid)||
            items.Distinct().Count()!=items.Length)
            throw new ArgumentException("Require a real cycle and unique commodity catalogue.");
        var catalogue=items.ToHashSet();
        if(ordered.Any(r=>!r.Key.Province.IsValid||!r.Key.Owner.IsValid||
            !catalogue.Contains(r.Key.Commodity)||(r.ProducedMicro==0UL&&r.DemandMicro==0UL))||
            ordered.Select(r=>r.Key).Distinct().Count()!=ordered.Length)
            throw new ArgumentException("Require unique nonempty provincial rows.");
        SourceCycle=sourceCycle;
        Commodities=Array.AsReadOnly(items);Rows=Array.AsReadOnly(ordered);
    }
}

// Physical-side adapter. Only this side may inspect the native fine market
// and partition. No routing, pricing, settlement, publication or new state.
internal static class SuefProvinceEconomicOpeningProjector
{
    private sealed class Bucket
    {
        internal ulong Produced,Demand;
    }

    internal static SuefProvinceEconomicOpening Capture(SuefRecomposedFirstPublication accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        var presence=accepted.ProvincePresence??
            throw new InvalidOperationException("Require the existing fixed G12 province assignment.");
        if(accepted.Close.Economic.Ordinal!=accepted.State.Revision)
            throw new InvalidOperationException("Require the accepted cycle.");
        return Project(accepted.State.Revision,accepted.Close.Physical.Market,presence.ProvinceOf);
    }

    internal static SuefProvinceEconomicOpening Project(ulong cycle,
        FoundationPhysicalCommodityMarketInputs physical,
        Func<PhysicalTacticalTileId,StrategicCellId> provinceOf)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(provinceOf);
        var totals=new Dictionary<SuefProvinceCommodityKey,Bucket>();
        var assigned=new Dictionary<PhysicalTacticalTileId,StrategicCellId>();
        StrategicCellId Province(PhysicalTacticalTileId tile)
        {
            if(!assigned.TryGetValue(tile,out var province))
            {
                province=provinceOf(tile);
                if(!tile.IsValid||!province.IsValid)throw new ArgumentException("Require a bound province for every economic tile.");
                assigned.Add(tile,province);
            }
            return province;
        }
        Bucket For(PhysicalTacticalTileId tile,CivilizationId owner,CommodityId item)
        {
            var key=new SuefProvinceCommodityKey(Province(tile),owner,item);
            if(!totals.TryGetValue(key,out var bucket))totals.Add(key,bucket=new());
            return bucket;
        }
        foreach(var lot in physical.SupplyLots)
        {
            if(lot.CapacityMicroPerTurn==0UL)continue;
            var b=For(lot.Tile,lot.Owner,lot.Commodity);
            b.Produced=checked(b.Produced+lot.CapacityMicroPerTurn);
        }
        foreach(var line in physical.DemandByCivilization)
        {
            if(line.DemandMicro==0UL)continue;
            var b=For(line.Tile,line.Owner,line.Commodity);
            b.Demand=checked(b.Demand+line.DemandMicro);
        }
        var rows=totals.Select(p=>new SuefProvinceCommodityOpening(p.Key,p.Value.Produced,p.Value.Demand)).ToArray();
        if(rows.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro))!=physical.TotalActiveCapacityMicroPerTurn||
            rows.Aggregate(0UL,(sum,r)=>checked(sum+r.DemandMicro))!=physical.TotalCommodityDemandMicro)
            throw new InvalidOperationException("Provincial opening lost goods or demand.");
        // Independent physical market demand view must agree by province/item,
        // not merely by planet total. Attribution by owner is retained above.
        var expected=physical.MarketDemand.Where(d=>d.DemandMicro>0UL)
            .GroupBy(d=>(Province:Province(d.Tile),d.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var actual=rows.Where(r=>r.DemandMicro>0UL).GroupBy(r=>(r.Key.Province,r.Key.Commodity))
            .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        if(expected.Count!=actual.Count||expected.Any(p=>!actual.TryGetValue(p.Key,out var amount)||amount!=p.Value))
            throw new InvalidOperationException("Provincial demand does not reconcile with physical markets.");
        return new(cycle,physical.Commodities,rows);
    }
}
