using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Derived presentation evidence only. No producer-to-buyer pairing is
// invented from a shared receipt. The actual provincial pair, retained
// audited costs and cargo suffice for the regional sales report.
internal sealed class SuefProvincePlayerEvidence
{
    internal SuefVisibilitySnapshot Visibility {get;}
    internal SuefProvincePresenceHistory? Presence {get;}
    internal SuefLearnedProvinceNames Learned {get;}
    private readonly Dictionary<CivilizationId,IReadOnlyList<SuefProvincialSale>> _sales;
    private readonly IReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>> _tradeLoads;
    internal IReadOnlyList<SuefTradeLoad> TradeLoads(CivilizationId owner)
        =>_tradeLoads.GetValueOrDefault(owner)??Array.Empty<SuefTradeLoad>();
    private SuefProvincePlayerEvidence(SuefVisibilitySnapshot visibility,SuefProvincePresenceHistory? presence,
        SuefLearnedProvinceNames learned,Dictionary<CivilizationId,IReadOnlyList<SuefProvincialSale>> sales,
        IReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefTradeLoad>> tradeLoads)
    {Visibility=visibility;Presence=presence;Learned=learned;_sales=sales;_tradeLoads=tradeLoads;}

    internal IReadOnlyList<SuefProvincialSale> Sales(CivilizationId owner)
        =>_sales.GetValueOrDefault(owner)??Array.Empty<SuefProvincialSale>();

    internal static SuefProvincePlayerEvidence Read(SuefPreparedFaultWorld world,SuefPhysicalCalendar physical,
        WorldState accepted,SuefProvinceMarketPlan market,SuefProvinceGroundFlowAudit flow,
        SuefProvincePlayerEvidence? previous)
    {
        if(accepted.Revision!=market.SourceCycle||flow.SourceCycle!=market.SourceCycle||
            flow.Receipts.Count!=market.Receipts.Count)
            throw new ArgumentException("Require matching accepted provincial receipt evidence.");
        var visibility=SuefVisibilitySnapshot.BuildProvincial(accepted,world,flow);
        var opening=previous is null?SuefProvincePresenceHistory.Begin(world,physical.Beginning):previous.Presence;
        var presence=opening?.Advance(physical,accepted);
        var learned=previous?.Learned??SuefLearnedProvinceNames.Empty;
        if(presence is not null)
        {
            if(previous is null)
            {
                var genesis=opening??throw new InvalidOperationException("Missing genesis presence.");
                learned=learned.Observe(genesis.Assignment,physical.Beginning.SuefExploration!.Observations
                    .SelectMany(o=>o.KnownTiles.Select(t=>(o.Owner,genesis.ProvinceOf(t)))));
            }
            learned=learned.Observe(presence.Assignment,accepted.Civilizations.Civilizations
                .SelectMany(o=>visibility.For(o).Visible.Select(t=>(o,presence.ProvinceOf(t)))));
        }
        var sums=new Dictionary<(CivilizationId Owner,StrategicCellId Origin,StrategicCellId Destination),SuefProvincialSale>();
        if(presence is not null)
            for(int i=0;i<market.Receipts.Count;i++)
            {
                var r=market.Receipts[i];var a=flow.Receipts[i];
                if(a.ReceiptOrdinal!=i+1)throw new InvalidOperationException("Unordered provincial receipt audit.");
                var key=(r.Source.Domain.Owner,r.Source.Domain.Province,r.Target.Province);
                var old=sums.GetValueOrDefault(key)??new SuefProvincialSale(key.Item2,key.Item3,0,0,0,0,0,0);
                sums[key]=old with {CargoMicro=old.CargoMicro+r.CargoMicro,GrossScaled=old.GrossScaled+r.GrossScaled,
                    FreightScaled=old.FreightScaled+a.FreightScaled,TollScaled=old.TollScaled+a.TollScaled,
                    TaxScaled=old.TaxScaled+r.TaxScaled,NetScaled=old.NetScaled+a.NetScaled};
            }
        var sales=sums.GroupBy(p=>p.Key.Owner).ToDictionary(g=>g.Key,g=>
            (IReadOnlyList<SuefProvincialSale>)Array.AsReadOnly(g.Select(p=>p.Value)
                .OrderBy(p=>p.Origin.Value).ThenBy(p=>p.Destination.Value).ToArray()));
        // Every reported endpoint must already be disclosed by the
        // owner's actual sales, not by a hypothetical candidate route.
        if(presence is not null)
            foreach(var (owner,rows) in sales)
            {
                var disclosed=visibility.For(owner).CommercialVisible.Select(presence.ProvinceOf).ToHashSet();
                if(rows.Any(r=>!disclosed.Contains(r.Origin)||!disclosed.Contains(r.Destination)||
                    r.GrossScaled!=r.FreightScaled+r.TollScaled+r.TaxScaled+r.NetScaled))
                    throw new InvalidOperationException("Invalid scoped provincial report.");
            }
        return new(visibility,presence,learned,sales,flow.SellerTradeLoads);
    }
}
