using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Conditional comparison of one worker's best supported full-turn output
// at either endpoint, using the SAME observed source seller-net unit vector.
// Unknown items remain explicitly counted; a partial estimate is not an
// exhaustive optimum and must not authorize a move on its own.
internal sealed record FoundationAiExpansionEstimate(
    ulong CandidateId, PhysicalWorkerId Worker, FoundationAiAdjacentOpportunity Edge,
    BigInteger? SourceNet, BigInteger? DestinationNet,
    int SourceUnknownItems,int DestinationUnknownItems,
    FoundationEconomicOpportunityQuote? Quote)
{
    internal static FoundationAiExpansionEstimate Create(ulong id,PhysicalWorkerId worker,
        FoundationAiAdjacentOpportunity edge,FoundationAiRealizedIncomeEvidence source,
        IReadOnlyDictionary<CommodityId,ulong> origin,
        IReadOnlyDictionary<CommodityId,ulong> destination)
    {
        if(id==0UL || source.Node!=edge.Source || edge.CrossingTimeMicro==0UL ||
            edge.FareScaled.Sign<0 || (!edge.IsNaval && !edge.FareScaled.IsZero))
            throw new ArgumentException("Invalid expansion evidence.");
        var observations=source.Items.Where(i=>i.SoldMicro>0UL).ToDictionary(i=>i.Commodity);
        (BigInteger? Best,int Unknown) Read(IReadOnlyDictionary<CommodityId,ulong> outputs)
        {
            BigInteger? best=null;
            int unknown=0;
            foreach(var item in outputs)
            {
                if(item.Value==0UL) continue;
                if(!observations.TryGetValue(item.Key,out var observed)) { unknown++; continue; }
                var value=observed.EstimateAtObservedUnitNet(item.Value)!.Value;
                if(best is null || value>best.Value) best=value;
            }
            // Physical zero across all available activities is known.
            if(best is null && unknown==0) best=BigInteger.Zero;
            return (best,unknown);
        }
        var a=Read(origin);
        var b=Read(destination);
        var quote=a.Best.HasValue && b.Best.HasValue
            ? new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.Expansion,
                id,edge.CrossingTimeMicro,edge.FareScaled,a.Best.Value,b.Best.Value-a.Best.Value)
            : null;
        return new(id,worker,edge,a.Best,b.Best,a.Unknown,b.Unknown,quote);
    }
}
