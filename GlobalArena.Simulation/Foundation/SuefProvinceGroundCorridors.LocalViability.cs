using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

using Arc = GlobalArena.Simulation.Foundation.SuefProvinceDirectGroundStep;

namespace GlobalArena.Simulation.Foundation;

// Physical-side proportional netting of internal planning quotes.
// Actual integer endpoint flows remain the settlement authority.
// Net the existing collection/distribution trees for an entire source
// and pool under proportional endpoint quotas. No worker-pair matrix,
// new route search, or assumption that transport within a province is free.
internal sealed partial class SuefProvinceGroundCorridors
{
    // Uniformly compile every same-domain source/pool quote before the
    // outer market runs. No geographical preference or selective rescue.
    internal IReadOnlyList<SuefProvinceMarketQuote> CompileNettedLocalQuotes(
        SuefProvinceLocalEconomy local,SuefProvinceSharedDemand shared)
    {
        static BigInteger Mean(BigInteger weighted,ulong quantity)=>(weighted+quantity-1)/quantity;
        var sinks=PoolAccess.ToLookup(q=>(q.Domain,q.Pool.Commodity));
        var quotes=new List<SuefProvinceMarketQuote>();
        foreach(var source in AccessQuotes.Where(q=>q.ProducedMicro>0UL))
            foreach(var sink in sinks[(source.Domain,source.Commodity)])
                quotes.Add(ReadNettedLocalQuote(local,shared,new(new(source.Domain,source.Commodity),sink.Pool,
                    Mean(source.SourcePhysicalWeighted,source.ProducedMicro)+Mean(sink.SinkPhysicalWeighted,sink.DemandMicro),
                    Mean(source.SourceTariffWeighted,source.ProducedMicro)+Mean(sink.SinkTariffWeighted,sink.DemandMicro))));
        return quotes.AsReadOnly();
    }

    internal SuefProvinceMarketQuote ReadNettedLocalQuote(SuefProvinceLocalEconomy local,
        SuefProvinceSharedDemand shared,SuefProvinceMarketQuote original)
    {
        var domain=original.Source.Domain;var item=original.Source.Commodity;
        if(SourceCycle!=local.Gross.SourceCycle||SourceCycle!=shared.SourceCycle||
            original.Target.Commodity!=item||original.Target.Province!=domain.Province)
            throw new ArgumentException("Require same-opening internal trade.");
        var tree=_settlementTrees[domain];
        var producers=local.SitesOf(domain).Where(s=>s.Commodity==item&&s.ProducedMicro>0UL).ToArray();
        var consumers=shared.SitesFor(domain).Where(s=>s.Pool==original.Target).ToArray();
        ulong supply=producers.Aggregate(0UL,(sum,s)=>checked(sum+s.ProducedMicro));
        ulong demand=consumers.Aggregate(0UL,(sum,s)=>checked(sum+s.DemandMicro));
        if(supply==0||demand==0)throw new ArgumentException("Missing internal endpoints.");
        BigInteger denominator=new BigInteger(supply)*demand;
        var edges=new Dictionary<PhysicalTacticalEdgeId,(Arc? Forward,Arc? Reverse,BigInteger AB,BigInteger BA)>();
        void Add(Arc arc,BigInteger weight)
        {
            var old=edges.GetValueOrDefault(arc.Edge);
            if(arc.From.FineStrategicCellId.Value<arc.To.FineStrategicCellId.Value)
                edges[arc.Edge]=(arc,old.Reverse,old.AB+weight,old.BA);
            else edges[arc.Edge]=(old.Forward,arc,old.AB,old.BA+weight);
        }
        foreach(var site in producers)
        {
            var at=site.Tile;BigInteger weight=new BigInteger(site.ProducedMicro)*demand;
            while(at!=tree.Anchor)
            {
                var step=tree.Reverse[at].Step!;
                Add(step,weight);at=step.To;
            }
        }
        foreach(var site in consumers)
        {
            var at=site.Tile;BigInteger weight=new BigInteger(site.DemandMicro)*supply;
            while(at!=tree.Anchor)
            {
                var step=tree.Forward[at].Step!;
                Add(step,weight);at=step.From;
            }
        }
        BigInteger physical=0,tariff=0;
        foreach(var edge in edges.Values)
        {
            var net=edge.AB-edge.BA;
            if(net.IsZero)continue;
            var step=net.Sign>0?edge.Forward!:edge.Reverse!;
            var volume=BigInteger.Abs(net);
            physical+=volume*step.Rate;tariff+=volume*step.Tariff;
        }
        BigInteger Ceil(BigInteger value)=>(value+denominator-1)/denominator;
        var p=Ceil(physical);var t=Ceil(tariff);
        if(p>original.PhysicalHalfMicro||t>original.TariffHalfMicro)
            throw new InvalidOperationException("Netted local cost exceeded original representative quote.");
        return original with {PhysicalHalfMicro=p,TariffHalfMicro=t};
    }
}
