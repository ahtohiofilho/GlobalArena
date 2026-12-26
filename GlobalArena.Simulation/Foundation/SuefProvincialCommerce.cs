using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Observed origin/destination flows from the accepted own-seller receipts,
// not route legs, demand forecasts, sovereignty or a second market solver.
// Different commodities are combined only in the existing common cargo
// unit and exact monetary scale. Same-province sales remain in the report.
internal sealed record SuefProvincialSale(StrategicCellId Origin,StrategicCellId Destination,
    BigInteger CargoMicro,BigInteger GrossScaled,BigInteger FreightScaled,
    BigInteger TollScaled,BigInteger TaxScaled,BigInteger NetScaled);

internal static class SuefProvincialCommerce
{
    internal static IReadOnlyList<SuefProvincialSale> Project(CivilizationId owner,
        IEnumerable<FoundationRiverShadowSale> sales,FoundationCommodityCargoConversionPolicy cargo,
        IReadOnlySet<PhysicalTacticalTileId> disclosed,Func<PhysicalTacticalTileId,StrategicCellId> provinceOf)
    {
        // Restrict before resolving either endpoint. Never let a review
        // payload or a foreign sale enlarge ordinary player knowledge.
        var rows=sales.Where(s=>s.Seller==owner&&s.GoodsMicro>0UL&&
            disclosed.Contains(s.Source)&&disclosed.Contains(s.Destination))
            .GroupBy(s=>(Origin:provinceOf(s.Source),Destination:provinceOf(s.Destination)))
            .OrderBy(g=>g.Key.Origin.Value).ThenBy(g=>g.Key.Destination.Value)
            .Select(g=>new SuefProvincialSale(g.Key.Origin,g.Key.Destination,
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+cargo.CargoMicro(s.Commodity,s.GoodsMicro)),
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled),
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.FreightScaled),
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.TollScaled),
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.TaxScaled),
                g.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.NetScaled))).ToArray();
        if(rows.Any(r=>r.GrossScaled!=r.FreightScaled+r.TollScaled+r.TaxScaled+r.NetScaled))
            throw new InvalidOperationException("Provincial sales do not reconcile with accepted receipts.");
        return Array.AsReadOnly(rows);
    }
}
