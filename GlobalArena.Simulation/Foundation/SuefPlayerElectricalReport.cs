using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Accepted quantities, not a forecast or a second grid. Source and sink
// remain distinct: generation is attributed at the seller's physical tile,
// consumption at the buyer's. Never add the two together as energy produced.
internal sealed record SuefPlayerElectricalTotals(SuefPlayerElectricalReading Energy,
    BigInteger RevenueScaled,BigInteger PurchaseBurdenScaled);
internal sealed record SuefPlayerElectricalNode(PhysicalTacticalTileId Node,
    SuefPlayerElectricalTotals Totals,ulong? LocalPurchasePriceMicro);
internal sealed record SuefPlayerElectricalProvince(StrategicCellId Province,SuefPlayerElectricalTotals Totals);
internal sealed record SuefPlayerElectricalLine(PhysicalTacticalEdgeId Edge,ulong CapacityMicro,ulong UsedMicro,uint RetentionMicro);

internal sealed record SuefPlayerElectricalReport(ulong SourceCycle,SuefPlayerElectricalTotals Totals,
    IReadOnlyList<SuefPlayerElectricalNode> Nodes,IReadOnlyList<SuefPlayerElectricalProvince> Provinces,
    IReadOnlyList<SuefPlayerElectricalLine> Lines)
{
    private static SuefPlayerElectricalTotals Sum(IEnumerable<SuefPlayerElectricalTotals> rows)
    {
        BigInteger available=0,injected=0,delivered=0,loss=0,demand=0,received=0,unmet=0,revenue=0,burden=0;
        foreach(var r in rows)
        {
            available+=r.Energy.Available;injected+=r.Energy.Injected;
            delivered+=r.Energy.DeliveredByOwnPlants;loss+=r.Energy.OwnPlantLoss;
            demand+=r.Energy.Demand;received+=r.Energy.Received;unmet+=r.Energy.Unmet;
            revenue+=r.RevenueScaled;burden+=r.PurchaseBurdenScaled;
        }
        return new(new(available,injected,delivered,loss,demand,received,unmet),revenue,burden);
    }

    internal static SuefPlayerElectricalReport Project(FoundationElectricalClose close,CivilizationId owner,ulong cycle,
        IReadOnlySet<PhysicalTacticalTileId>? disclosed=null,Func<PhysicalTacticalTileId,StrategicCellId>? provinceOf=null)
    {
        // Filter every contribution by owner before grouping or mapping.
        // In particular, do not publish a foreign buyer, seller, or route.
        var supply=close.Balance.Supply.Where(r=>r.Supply.Site.Owner==owner).ToDictionary(r=>r.Supply.Site.Node);
        var sales=close.Sales.Where(r=>r.Dispatch.Seller.Owner==owner).ToLookup(r=>r.Dispatch.Seller.Node);
        var receipts=close.Receipts.Where(r=>r.Demand.Demand.Site.Owner==owner).ToDictionary(r=>r.Demand.Demand.Site.Node);
        var rows=supply.Keys.Concat(receipts.Keys).Concat(sales.Select(g=>g.Key)).Distinct()
            .OrderBy(n=>n.FineStrategicCellId.Value).Select(node=>
        {
            var source=supply.GetValueOrDefault(node);var sink=receipts.GetValueOrDefault(node);
            var ownSales=sales[node];
            var nodeTotals=new SuefPlayerElectricalTotals(new(source?.Supply.AvailableMicro??0UL,source?.InjectedMicro??0UL,
                ownSales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.Transfer.DeliveredMicro),
                ownSales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Dispatch.Transfer.LossMicro),
                sink?.Demand.Demand.RequestedMicro??0UL,sink?.Demand.DeliveredMicro??0UL,sink?.Maintenance.UnmetMicro??0UL),
                ownSales.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.GrossScaled),sink?.Maintenance.BurdenScaled??BigInteger.Zero);
            return new SuefPlayerElectricalNode(node,nodeTotals,sink?.PriceMicro);
        }).ToArray();
        var totals=Sum(rows.Select(r=>r.Totals));
        var finance=close.Finances.Single(f=>f.Owner==owner);
        if(totals.Energy.Injected!=totals.Energy.DeliveredByOwnPlants+totals.Energy.OwnPlantLoss||
            totals.Energy.Demand!=totals.Energy.Received+totals.Energy.Unmet||
            totals.RevenueScaled!=finance.CreditScaled||totals.PurchaseBurdenScaled!=finance.BurdenScaled)
            throw new InvalidOperationException("Own electrical reading must reconcile to accepted grid and finances.");
        var visible=rows.Where(r=>disclosed is null||disclosed.Contains(r.Node)).ToArray();
        var provinces=provinceOf is null?Array.Empty<SuefPlayerElectricalProvince>():
            visible.GroupBy(r=>provinceOf(r.Node)).OrderBy(g=>g.Key.Value)
                .Select(g=>new SuefPlayerElectricalProvince(g.Key,Sum(g.Select(r=>r.Totals)))).ToArray();
        // An owned commissioned line is already an own asset. Only its
        // total use is shown, without participants or routes of foreign trades.
        var lines=close.Balance.Lines.Where(l=>l.Line.Owner==owner).OrderBy(l=>l.Line.Edge.FineStrategicEdgeId.Value)
            .Select(l=>new SuefPlayerElectricalLine(l.Line.Edge,l.Line.CapacityMicroPerTurn,l.UsedMicro,l.Line.RetentionMicro)).ToArray();
        return new(cycle,totals,Array.AsReadOnly(visible),Array.AsReadOnly(provinces),Array.AsReadOnly(lines));
    }
}
