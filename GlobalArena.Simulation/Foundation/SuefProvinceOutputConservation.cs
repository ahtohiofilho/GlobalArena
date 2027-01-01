using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// ECON-DEMAND-03A: verify quantity disposition at the existing market
// boundary. The plan already retains every produced/sold/unsold balance;
// this adds no market, storage, price, disposal fee or canonical state.
internal static class SuefProvinceOutputConservation
{
    internal static void Require(SuefProvinceMarketPlan market)
    {
        if(market.SourceCycle==0UL||
            market.Supply.Any(b=>b.ProducedMicro==0UL||b.SoldMicro>b.ProducedMicro)||
            market.Supply.Select(b=>b.Source).Distinct().Count()!=market.Supply.Count||
            market.Prices.Any(p=>p.DemandMicro==0UL||
                (p.ReceivedMicro==0UL)!=(p.PriceMicro is null))||
            market.Prices.Select(p=>p.Pool).Distinct().Count()!=market.Prices.Count)
            throw new ArgumentException("Invalid output disposition balances.");
        var sources=market.Supply.ToDictionary(b=>b.Source);
        var pools=market.Prices.ToDictionary(p=>p.Pool);
        var sold=new Dictionary<SuefProvinceSupplyKey,ulong>();
        var received=new Dictionary<SuefProvincePricePoolKey,ulong>();
        foreach(var r in market.Receipts)
        {
            if(r.GoodsMicro==0UL||!sources.ContainsKey(r.Source)||
                !pools.TryGetValue(r.Target,out var p)||r.Source.Commodity!=r.Target.Commodity||
                p.PriceMicro!=r.PriceMicro)
                throw new ArgumentException("Disposition requires actual matching sale and receipt.");
            sold[r.Source]=checked(sold.GetValueOrDefault(r.Source)+r.GoodsMicro);
            received[r.Target]=checked(received.GetValueOrDefault(r.Target)+r.GoodsMicro);
        }
        if(market.Supply.Any(b=>sold.GetValueOrDefault(b.Source)!=b.SoldMicro)||
            market.Prices.Any(p=>received.GetValueOrDefault(p.Pool)!=p.ReceivedMicro))
            throw new InvalidOperationException("Output disposition does not reconcile to receipts.");
        // Per-source produced = sold + unsold follows from the verified
        // bound above and the existing exact remainder property. Per-item
        // sold = received follows from the same receipt on both sides.
    }
}
