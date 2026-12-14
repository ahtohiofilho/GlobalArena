using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Actual settled interval by physical market and owner. A row may have no
// current stationary worker (travel, prior presence or installed demand).
// Quantities from different commodities are never collapsed into a score.
internal sealed record SuefConnectedCommodityReading(PhysicalTacticalTileId Node,CommodityId Item,
    BigInteger ProducedMicro,BigInteger DemandMicro,BigInteger ReceivedMicro,
    BigInteger SameNodeReceivedMicro,BigInteger DomesticIntertileReceivedMicro,BigInteger ImportedMicro,
    BigInteger SameNodeSoldMicro,BigInteger DomesticIntertileSoldMicro,BigInteger ExportedMicro,
    BigInteger SellerNetScaled,BigInteger SellerTaxScaled,BigInteger PhysicalFreightScaled,
    BigInteger ExternalTollsPaidScaled,BigInteger? MaintenanceBurdenScaled)
{
    internal BigInteger MaintainedMicro=>BigInteger.Min(DemandMicro,ReceivedMicro);
    internal BigInteger UnmetMicro=>DemandMicro-MaintainedMicro;
    internal BigInteger ExcessMicro=>ReceivedMicro-MaintainedMicro;
    // Tax is returned to the same civilization, but toll income has no
    // source-node assignment here. Freight and outgoing tolls already
    // reduce SellerNetScaled; do not deduct them again.
    internal BigInteger? OperatingContributionBeforeTollIncomeScaled=>
        MaintenanceBurdenScaled is { } burden?SellerNetScaled+SellerTaxScaled-burden:null;
}
internal sealed record SuefConnectedEconomyReading(CivilizationId Owner,ulong SourceCycle,
    IReadOnlyList<SuefConnectedCommodityReading> Rows,BigInteger TollIncomeScaled,
    BigInteger? ObservedOperatingResultScaled,bool MaintenanceSettled);

internal static class SuefConnectedEconomy
{
    internal static SuefConnectedEconomyReading? Read(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        if(!state.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown economic owner.",nameof(owner));
        var close=session.LatestAccepted;
        if(close is null) return null;
        if(!ReferenceEquals(close.State,state))
            throw new InvalidOperationException("Connected economy requires exact accepted close.");
        var witness=close.Witness;
        var account=witness.Accounts.Single(a=>a.Civilization==owner);
        var rows=Project(owner,witness.Demand,witness.Supply,witness.Lines,close.Maintenance);
        BigInteger Sum(Func<SuefConnectedCommodityReading,BigInteger> f)=>
            rows.Aggregate(BigInteger.Zero,(sum,row)=>sum+f(row));
        if(Sum(r=>r.SellerNetScaled)!=account.SellerNetScaled ||
            Sum(r=>r.SellerTaxScaled)!=account.RevenueTaxScaled ||
            Sum(r=>r.PhysicalFreightScaled)!=account.PhysicalFreightScaled ||
            Sum(r=>r.ExternalTollsPaidScaled)!=account.ExternalTollsPaidScaled)
            throw new InvalidOperationException("Local seller evidence fails civilization reconciliation.");
        BigInteger? result=close.Maintenance is null?null:
            Sum(r=>r.OperatingContributionBeforeTollIncomeScaled!.Value)+account.TollIncomeScaled;
        if(close.Sustainability is { } sustainability &&
            result!=sustainability.Finances.Single(f=>f.Owner==owner).OperatingResultScaled)
            throw new InvalidOperationException("Connected operating result fails sustainability reconciliation.");
        return new(owner,state.Revision,rows,account.TollIncomeScaled,result,
            state.Treasury.LastSuefMaintenanceSettlementCycleOrdinal==state.Revision);
    }

    internal static IReadOnlyList<SuefConnectedCommodityReading> Project(CivilizationId owner,
        IEnumerable<FoundationPhysicalCommodityDemandLine> demand,
        IEnumerable<FoundationPhysicalSupplyLot> supply,
        IEnumerable<FoundationPhysicalEconomicAccountingLine> lines,
        SuefRealizedMaintenance.Reading? maintenance)
    {
        var needs=demand.Where(d=>d.Owner==owner).ToLookup(d=>(Node:d.Tile,Item:d.Commodity));
        var goods=supply.Where(s=>s.Owner==owner).ToLookup(s=>(Node:s.Tile,Item:s.Commodity));
        var sales=lines.Where(l=>l.Seller==owner).ToLookup(l=>(Node:l.SourceTile,Item:l.Commodity));
        var receipts=lines.Where(l=>l.Buyer==owner).ToLookup(l=>(Node:l.BuyerTile,Item:l.Commodity));
        var burden=maintenance?.Buckets.Where(b=>b.Owner==owner).ToDictionary(b=>(Node:b.Node,Item:b.Item));
        var keys=needs.Select(g=>g.Key).Concat(goods.Select(g=>g.Key))
            .Concat(sales.Select(g=>g.Key)).Concat(receipts.Select(g=>g.Key)).Distinct()
            .OrderBy(k=>k.Node.FineStrategicCellId.Value).ThenBy(k=>k.Item.Value);
        var rows=new List<SuefConnectedCommodityReading>();
        foreach(var key in keys)
        {
            var incoming=receipts[key];var outgoing=sales[key];
            BigInteger Quantity(IEnumerable<FoundationPhysicalEconomicAccountingLine> items)
                =>items.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GoodsMicro);
            BigInteger d=needs[key].Aggregate(BigInteger.Zero,(sum,x)=>sum+x.DemandMicro);
            BigInteger q=goods[key].Aggregate(BigInteger.Zero,(sum,x)=>sum+x.CapacityMicroPerTurn);
            BigInteger received=Quantity(incoming);
            var bucket=burden?.GetValueOrDefault(key);
            if(maintenance is not null && (d>0 || received>0) &&
                (bucket is null || bucket.Market.DemandMicro!=d || bucket.Market.ReceivedMicro!=received))
                throw new InvalidOperationException("Local receipt evidence fails maintenance reconciliation.");
            rows.Add(new(key.Node,key.Item,q,d,received,
                Quantity(incoming.Where(l=>l.Seller==owner && l.SourceTile==key.Node)),
                Quantity(incoming.Where(l=>l.Seller==owner && l.SourceTile!=key.Node)),
                Quantity(incoming.Where(l=>l.Seller!=owner)),
                Quantity(outgoing.Where(l=>l.Buyer==owner && l.BuyerTile==key.Node)),
                Quantity(outgoing.Where(l=>l.Buyer==owner && l.BuyerTile!=key.Node)),
                Quantity(outgoing.Where(l=>l.Buyer!=owner)),
                outgoing.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled),
                outgoing.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerTaxScaled),
                outgoing.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.PhysicalFreightScaled),
                outgoing.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.ExternalTollsScaled),
                maintenance is null?null:bucket?.Market.BurdenScaled??BigInteger.Zero));
        }
        return rows.AsReadOnly();
    }
}
