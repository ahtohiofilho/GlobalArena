using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Read-only observations derived from an actual accepted close.
/// Price is supplier-scoped realized gross less physical freight and tariffs
/// (before revenue tax), never another civilization's quote. Anchor the
/// existing local marginal proxy by the ratio to its previous local-only
/// price. Missing observations fall back to the original local proxy.
/// This is a lagged heuristic, not a new market, route plan or settlement.</summary>
internal sealed class SuefMarketSignals
{
    private sealed record Receipt(BigInteger NetBeforeTax,ulong Goods,BigInteger LocalPrice);
    private readonly Dictionary<(PhysicalTacticalTileId Node,CommodityId Item),ulong> _demand;
    private readonly Dictionary<(CivilizationId Owner,PhysicalTacticalTileId Node,CommodityId Item),Receipt> _receipts;
    private SuefMarketSignals(Dictionary<(PhysicalTacticalTileId,CommodityId),ulong> demand,
        Dictionary<(CivilizationId,PhysicalTacticalTileId,CommodityId),Receipt> receipts)
    { _demand=demand; _receipts=receipts; }

    internal static SuefMarketSignals From(IEnumerable<FoundationPhysicalCommodityDemandLine> demand,
        IEnumerable<FoundationPhysicalSupplyLot> supply,IEnumerable<FoundationPhysicalEconomicAccountingLine> lines)
    {
        var localDemand=demand.GroupBy(d=>(d.Tile,d.Commodity)).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        var localSupply=supply.GroupBy(s=>(s.Tile,s.Commodity)).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn)));
        var receipts=lines.GroupBy(l=>(l.Seller,l.SourceTile,l.Commodity)).ToDictionary(g=>g.Key,g=>
        {
            ulong goods=g.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro));
            var net=g.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.GrossScaled-l.PhysicalFreightScaled-l.ExternalTollsScaled);
            if(goods==0UL || net.Sign<0) throw new InvalidOperationException("Invalid settled supplier signal.");
            var key=(g.Key.SourceTile,g.Key.Commodity);
            ulong q=localSupply.GetValueOrDefault(key),d=localDemand.GetValueOrDefault(key);
            BigInteger local=q==0UL?BigInteger.Zero:FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)d*1_000_000UL*1_000_000UL/q);
            return new Receipt(net,goods,local);
        });
        return new(localDemand,receipts);
    }

    internal BigInteger Adjust(CivilizationId owner,PhysicalTacticalTileId node,CommodityId item,BigInteger localMarginal)
    {
        if(!_receipts.TryGetValue((owner,node,item),out var receipt) || receipt.LocalPrice.IsZero) return localMarginal;
        // Gross marginal is goods-micro * price-micro. The existing
        // accounting scale adds basis points; cancel that factor exactly.
        return localMarginal*receipt.NetBeforeTax/
            (receipt.Goods*receipt.LocalPrice*FoundationPhysicalEconomicAccountingProposal.BasisPoints);
    }

    // Relative difference to the preceding nonzero value. A new/lost
    // positive demand or a new/lost price observation is a discrete event.
    // Compare rational realized prices without rounding to integer quotes.
    internal static bool Significant(BigInteger oldNumerator,BigInteger oldDenominator,
        BigInteger newNumerator,BigInteger newDenominator,uint threshold)
    {
        if(threshold==0U || oldNumerator.Sign<0 || newNumerator.Sign<0 ||
            oldDenominator.Sign<=0 || newDenominator.Sign<=0) throw new ArgumentException("Invalid market signal comparison.");
        var before=oldNumerator*newDenominator;
        var after=newNumerator*oldDenominator;
        if(before.IsZero || after.IsZero) return before!=after;
        return BigInteger.Abs(after-before)*10_000U>=before*threshold;
    }

    internal PhysicalTacticalTileId[] ChangedNodes(SuefMarketSignals prior,uint threshold)
    {
        if(threshold==0U) throw new ArgumentOutOfRangeException(nameof(threshold));
        var nodes=new HashSet<PhysicalTacticalTileId>();
        foreach(var key in _demand.Keys.Concat(prior._demand.Keys).Distinct())
            if(Significant(prior._demand.GetValueOrDefault(key),BigInteger.One,
                _demand.GetValueOrDefault(key),BigInteger.One,threshold)) nodes.Add(key.Node);
        foreach(var key in _receipts.Keys.Concat(prior._receipts.Keys).Distinct())
        {
            bool had=prior._receipts.TryGetValue(key,out var old),has=_receipts.TryGetValue(key,out var next);
            if(had!=has || (had && has && Significant(old!.NetBeforeTax,old.Goods,next!.NetBeforeTax,next.Goods,threshold)))
                nodes.Add(key.Node);
        }
        return nodes.OrderBy(n=>n.FineStrategicCellId.Value).ToArray();
    }
}
