using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Same capital-response functions at the two investment levels. Ratio
// applies to the prior realized production mix at constant effort and H,
// not to a new market equilibrium or newly allocated workforce.
internal sealed record FoundationAiCapitalOutputChange(
    CommodityId Commodity, ulong BeforeTechnical, ulong AfterTechnical);

internal sealed record FoundationAiProductiveEstimate(
    ulong CandidateId, FoundationAiProductiveOpportunity Candidate,
    int ObservedItems, int UnknownItems,
    FoundationEconomicOpportunityQuote? Quote)
{
    internal static FoundationAiProductiveEstimate Create(ulong id,
        FoundationAiProductiveOpportunity candidate,FoundationAiRealizedIncomeEvidence evidence,
        IReadOnlyList<FoundationAiCapitalOutputChange> changes,BigInteger fundingScaled)
    {
        if(id==0UL || candidate.Target.Node!=evidence.Node || candidate.MoneyMicro==0UL ||
            candidate.RequiredWorkMicro==0UL || fundingScaled.Sign<=0 ||
            changes.Select(c=>c.Commodity).Distinct().Count()!=changes.Count ||
            changes.Any(c=>c.AfterTechnical<c.BeforeTechnical))
            throw new ArgumentException("Invalid productive opportunity evidence.");
        var sales=evidence.Items.Where(i=>i.SoldMicro>0UL).ToDictionary(i=>i.Commodity);
        BigInteger gain=0;
        int observed=0,unknown=0;
        foreach(var c in changes)
        {
            if(c.AfterTechnical==c.BeforeTechnical) continue;
            if(c.BeforeTechnical==0UL || !sales.TryGetValue(c.Commodity,out var sold))
            {
                unknown++;
                continue;
            }
            gain+=sold.NetSalesScaled*(c.AfterTechnical-c.BeforeTechnical)/c.BeforeTechnical;
            observed++;
        }
        var builder=evidence.ObservedNetPerProductiveTurnScaled;
        // One uninterrupted local builder, capital is read at opening.
        // Round delay to the next opening; conservatively charge the mean
        // builder rate for that whole interval (residual production omitted).
        const ulong whole=FoundationEconomicOpportunityComparison.MicroTurnsPerTurn;
        BigInteger rounded=((BigInteger)candidate.RequiredWorkMicro+whole-1)/whole*whole;
        var quote=builder.HasValue && (observed>0 || unknown==0) && rounded<=ulong.MaxValue
            ? new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.ProductiveCapital,id,
                (ulong)rounded,fundingScaled,builder.Value,gain)
            : null;
        return new(id,candidate,observed,unknown,quote);
    }
}
