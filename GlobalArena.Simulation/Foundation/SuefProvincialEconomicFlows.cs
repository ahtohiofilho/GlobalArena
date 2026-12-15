using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Null province is an explicit unresolved boundary bucket, not a
// fictitious province. In particular, overlapping boards cannot justify
// assigning an aggregated physical market lot twice.
internal sealed record SuefProvincialMarketKey(CivilizationId Owner,StrategicCellId? Province,CommodityId Item);
internal sealed record SuefProvincialMarketFlow(SuefProvincialMarketKey Key,
    BigInteger SupplyMicro,BigInteger DemandMicro,BigInteger SoldMicro,BigInteger ReceivedMicro,
    BigInteger GrossScaled,BigInteger FreightScaled,BigInteger TaxScaled,BigInteger ExternalTollsPaidScaled,
    BigInteger SellerNetScaled,BigInteger MaintenanceBurdenScaled)
{
    internal BigInteger ResultBeforeTollIncomeScaled=>SellerNetScaled+TaxScaled-MaintenanceBurdenScaled;
}
internal sealed record SuefProvincialTradeFlow(SuefProvincialMarketKey Seller,SuefProvincialMarketKey Buyer,
    BigInteger GoodsMicro,BigInteger GrossScaled);
internal sealed record SuefProvincialOwnerReconciliation(CivilizationId Owner,BigInteger ResultBeforeTollIncomeScaled,
    BigInteger UnallocatedTollIncomeScaled,BigInteger OperatingResultScaled);

internal sealed record SuefProvincialEconomicFlows(ulong SourceCycle,IReadOnlyList<SuefProvincialMarketFlow> Markets,
    IReadOnlyList<SuefProvincialTradeFlow> Trade,IReadOnlyList<SuefProvincialOwnerReconciliation> Owners)
{
    private sealed class Totals
    {
        internal BigInteger Supply,Demand,Sold,Received,Gross,Freight,Tax,Tolls,Net,Burden;
        internal SuefProvincialMarketFlow Freeze(SuefProvincialMarketKey key)
            =>new(key,Supply,Demand,Sold,Received,Gross,Freight,Tax,Tolls,Net,Burden);
    }

    // Read the accepted close only. No repricing, demand forecast, new
    // treasury, maintenance debit or province-specific economic law.
    internal static SuefProvincialEconomicFlows Capture(SuefConsecutiveEconomicSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state=session.Current;
        var publication=session.LatestAccepted;
        if(publication is null || !ReferenceEquals(publication.State,state) ||
            publication.Maintenance is not { } maintenance || publication.Sustainability is not { } sustainability ||
            maintenance.SourceCycle!=state.Revision || sustainability.SourceCycle!=state.Revision)
            throw new InvalidOperationException("Require exact accepted market and maintenance evidence.");
        var witness=publication.Witness;
        var people=state.Workers.Workers.ToDictionary(w=>w.Id);
        var boards=session.CurrentProvider.Geography.Boards;
        // Until historical province attribution is available, admit only
        // closes with stationary worker presence. Newborns have no close
        // presence; do not use them to retroactively classify receipts.
        if(witness.Timeline.Any(s=>!people.TryGetValue(s.Worker,out var w) ||
            w.TacticalTileId!=s.Node || !boards.TryGetValue(w.CellId,out var board) ||
            !board.Contains(s.Node.FineStrategicCellId)) || witness.MotionEvents.Count!=0)
            throw new InvalidOperationException("Provincial flows require stationary historical presence.");
        var residentRegions=witness.Timeline.Select(s=>people[s.Worker]).DistinctBy(w=>w.Id)
            .GroupBy(w=>(w.Owner,w.TacticalTileId!.Value))
            .ToDictionary(g=>g.Key,g=>g.Select(w=>w.CellId).Distinct().ToArray());
        var regions=new Dictionary<(CivilizationId,PhysicalTacticalTileId),StrategicCellId?>();
        SuefProvincialMarketKey Key(CivilizationId owner,PhysicalTacticalTileId node,CommodityId item)
        {
            if(!regions.TryGetValue((owner,node),out var province))
            {
                // Prefer actual owner presence. For infrastructure-only
                // nodes admit a province only if the geographic board is
                // unique. Never resolve competing assignments by rounding.
                var candidates=residentRegions.TryGetValue((owner,node),out var occupied)?occupied:
                    boards.Where(b=>b.Value.Contains(node.FineStrategicCellId)).Select(b=>b.Key).Take(2).ToArray();
                province=candidates.Length==1?candidates[0]:null;
                regions.Add((owner,node),province);
            }
            return new(owner,province,item);
        }
        var totals=new Dictionary<SuefProvincialMarketKey,Totals>();
        Totals For(SuefProvincialMarketKey key)
        {
            if(!totals.TryGetValue(key,out var row))totals.Add(key,row=new());
            return row;
        }
        foreach(var lot in witness.Supply)
            For(Key(lot.Owner,lot.Tile,lot.Commodity)).Supply+=lot.CapacityMicroPerTurn;
        foreach(var row in witness.Demand)
            For(Key(row.Owner,row.Tile,row.Commodity)).Demand+=row.DemandMicro;
        var trade=new Dictionary<(SuefProvincialMarketKey Seller,SuefProvincialMarketKey Buyer),
            (BigInteger Goods,BigInteger Gross)>();
        foreach(var line in witness.Lines)
        {
            var seller=Key(line.Seller,line.SourceTile,line.Commodity);
            var buyer=Key(line.Buyer,line.BuyerTile,line.Commodity);
            var sold=For(seller);
            sold.Sold+=line.GoodsMicro;
            sold.Gross+=line.GrossScaled;
            sold.Freight+=line.PhysicalFreightScaled;
            sold.Tax+=line.SellerTaxScaled;
            sold.Tolls+=line.ExternalTollsScaled;
            sold.Net+=line.SellerNetScaled;
            For(buyer).Received+=line.GoodsMicro;
            var sum=trade.GetValueOrDefault((seller,buyer));
            trade[(seller,buyer)]=(sum.Goods+line.GoodsMicro,sum.Gross+line.GrossScaled);
        }
        foreach(var bucket in maintenance.Buckets)
            For(Key(bucket.Owner,bucket.Node,bucket.Item)).Burden+=bucket.Market.BurdenScaled;
        var markets=totals.OrderBy(p=>p.Key.Owner.Value).ThenBy(p=>p.Key.Province?.Value??0UL)
            .ThenBy(p=>p.Key.Item.Value).Select(p=>p.Value.Freeze(p.Key)).ToArray();
        var links=trade.OrderBy(p=>p.Key.Seller.Owner.Value).ThenBy(p=>p.Key.Seller.Province?.Value??0UL)
            .ThenBy(p=>p.Key.Seller.Item.Value).ThenBy(p=>p.Key.Buyer.Owner.Value)
            .ThenBy(p=>p.Key.Buyer.Province?.Value??0UL)
            .Select(p=>new SuefProvincialTradeFlow(p.Key.Seller,p.Key.Buyer,p.Value.Goods,p.Value.Gross)).ToArray();
        if(markets.Any(m=>m.SupplyMicro!=m.SoldMicro ||
            m.GrossScaled!=m.FreightScaled+m.TaxScaled+m.ExternalTollsPaidScaled+m.SellerNetScaled) ||
            markets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.SoldMicro)!=
                markets.Aggregate(BigInteger.Zero,(sum,m)=>sum+m.ReceivedMicro))
            throw new InvalidOperationException("Provincial physical or monetary flows did not conserve settlement.");
        var owners=new List<SuefProvincialOwnerReconciliation>();
        foreach(var account in witness.Accounts.OrderBy(a=>a.Civilization.Value))
        {
            var rows=markets.Where(m=>m.Key.Owner==account.Civilization).ToArray();
            var finance=sustainability.Finances.Single(f=>f.Owner==account.Civilization);
            BigInteger Sum(Func<SuefProvincialMarketFlow,BigInteger> field)
                =>rows.Aggregate(BigInteger.Zero,(sum,m)=>sum+field(m));
            var result=Sum(m=>m.ResultBeforeTollIncomeScaled);
            // Beneficiary province needs audited route-level attribution.
            // Do not assign toll income to the seller's production province.
            if(Sum(m=>m.SellerNetScaled)!=account.SellerNetScaled ||
                Sum(m=>m.TaxScaled)!=account.RevenueTaxScaled ||
                Sum(m=>m.ExternalTollsPaidScaled)!=account.ExternalTollsPaidScaled ||
                Sum(m=>m.MaintenanceBurdenScaled)!=finance.BurdenScaled ||
                result+account.TollIncomeScaled!=finance.OperatingResultScaled)
                throw new InvalidOperationException("Provincial flows did not reconcile owner finance.");
            owners.Add(new(account.Civilization,result,account.TollIncomeScaled,finance.OperatingResultScaled));
        }
        if(!ReferenceEquals(state,session.Current) || !ReferenceEquals(publication,session.LatestAccepted))
            throw new InvalidOperationException("Opening changed during provincial flow reading.");
        return new(state.Revision,Array.AsReadOnly(markets),Array.AsReadOnly(links),owners.AsReadOnly());
    }
}
