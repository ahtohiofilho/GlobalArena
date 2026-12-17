using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached next-ledger candidate bound to an accepted close and
/// its exact opening. No runtime publication authority or default policy.</summary>
internal static class SuefVerifiedCapitalLossTransition
{
    // Bound diagnostic entry point: callers cannot substitute coefficients.
    internal static SuefSurvivingCapitalLedger Preview(WorldState opening,SuefFirstEconomicPublication accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        var policy=accepted.Witness.Provider.CapitalLossPreviewPolicy??
            throw new InvalidOperationException("No bound capital loss preview policy.");
        return Preview(opening,accepted,policy.Weights,policy.Inertia);
    }

    internal static SuefSurvivingCapitalLedger Preview(WorldState opening,
        SuefFirstEconomicPublication accepted,IEnumerable<SuefCapitalLossAudit.Weight> weights,
        SuefCapitalDegradationResponse.Inertia inertia)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(accepted);
        ArgumentNullException.ThrowIfNull(inertia);
        var hasher=new CanonicalWorldStateHasher();
        ulong cycle=accepted.Economic.Ordinal;
        if(accepted.Witness.Beginning!=hasher.Compute(opening) ||
            accepted.Hash!=hasher.Compute(accepted.State) ||
            cycle!=checked(opening.Revision+1UL) || accepted.State.Revision!=cycle ||
            accepted.Witness.Provider.CapitalTrackingInertiaDenominator!=inertia.Denominator)
            throw new InvalidOperationException("Loss preview requires the exact accepted opening and bound residue denominator.");
        var denominator=SuefCapitalDegradationResponse.Scale*inertia.Denominator;
        var prior=opening.SuefCapitalTracking;
        if(prior is null && opening.Revision!=0UL)
            throw new InvalidOperationException("Missing opening capital ledger.");
        var ledger=prior??SuefSurvivingCapitalLedger.Create(denominator);
        if(ledger.SourceCycle!=opening.Revision || ledger.ResidualDenominator!=denominator ||
            accepted.State.SuefCapitalTracking?.SourceCycle!=cycle ||
            accepted.State.SuefCapitalTracking?.ResidualDenominator!=denominator)
            throw new InvalidOperationException("Loss preview requires consecutive tracked closes.");
        var evidence=SuefCapitalLossAudit.Read(accepted,weights,inertia);
        // The diagnostic observes post-conquest titles. Reconstruct the
        // pre-transfer gross keys before evaluating this cycle's losses.
        var priorOwners=opening.ProductiveInfrastructure.Projects.GroupBy(p=>p.Target)
            .ToDictionary(g=>g.Key,g=>g.First().Investor);
        foreach(var order in accepted.Witness.ProductiveFunding)
            priorOwners.TryAdd(order.Target,order.Investor);
        var transfers=accepted.State.ProductiveInfrastructure.Projects.GroupBy(p=>p.Target)
            .Where(g=>priorOwners.TryGetValue(g.Key,out var owner) && owner!=g.First().Investor)
            .ToDictionary(g=>g.Key,g=>g.First().Investor);
        var priorEdges=opening.Constructions.Projects.GroupBy(p=>(p.Edge,p.SuefRiverBank))
            .ToDictionary(g=>g.Key,g=>g.First().Investor);
        foreach(var p in accepted.State.Constructions.Projects)
            priorEdges.TryAdd((p.Edge,p.SuefRiverBank),p.HistoricalInvestor);
        var edgeTransfers=accepted.State.Constructions.Projects.GroupBy(p=>(p.Edge,p.SuefRiverBank))
            .Where(g=>priorEdges[g.Key]!=g.First().Investor).ToDictionary(g=>g.Key,g=>g.First().Investor);
        var closingGross=SuefSurvivingCapitalLedger.Commissioned(accepted.State.Constructions,accepted.State.ProductiveInfrastructure)
            .ToDictionary(p=>p.Key.Target is { } target && transfers.ContainsKey(target)
                ?p.Key with {Owner=priorOwners[target]}:
                p.Key.Edge is { } edge && edgeTransfers.ContainsKey((edge,p.Key.RiverBank))
                ?p.Key with {Owner=priorEdges[(edge,p.Key.RiverBank)]}:p.Key,p=>p.Value);
        var maintained=AdvanceEvidence(opening,accepted.State,ledger,evidence,inertia,cycle,closingGross);
        return SuefMilitaryInfrastructureDamage.Apply(opening,maintained,accepted.Witness.Provider.MilitaryUnits?.Combat,
            accepted.Witness.MilitaryInfrastructure).AfterProductiveConquest(transfers).AfterEdgeConquest(edgeTransfers);
    }

    internal static SuefSurvivingCapitalLedger AdvanceEvidence(WorldState opening,WorldState ending,
        SuefSurvivingCapitalLedger ledger,SuefCapitalLossAudit.Reading evidence,
        SuefCapitalDegradationResponse.Inertia inertia,ulong cycle,
        IReadOnlyDictionary<SuefCapitalAssetKey,ulong>? closingGross=null)
    {
        var denominator=SuefCapitalDegradationResponse.Scale*inertia.Denominator;
        if(evidence.SourceCycle!=cycle || ledger.SourceCycle!=opening.Revision ||
            ledger.ResidualDenominator!=denominator || cycle!=checked(opening.Revision+1UL))
            throw new InvalidOperationException("Loss evidence must match the exact ledger cycle and scale.");
        var readings=evidence.Assets.ToDictionary(r=>new SuefCapitalAssetKey(r.Asset.Owner,
            r.Asset.Target,r.Asset.Edge,r.Asset.RiverBank));
        var before=SuefSurvivingCapitalLedger.Commissioned(opening.Constructions,opening.ProductiveInfrastructure);
        var after=closingGross??SuefSurvivingCapitalLedger.Commissioned(ending.Constructions,ending.ProductiveInfrastructure);
        var losses=new List<SuefSurvivingCapitalLedger.Loss>();
        foreach(var p in before)
        {
            var stock=ledger.Read(p.Key,p.Value);
            if(stock.SurvivingMoneyMicro==0UL)
            {
                if(readings.ContainsKey(p.Key)) throw new InvalidOperationException("Destroyed asset has installed demand.");
                continue;
            }
            // No positive integrated contribution in the accepted opening
            // means no material shortage. Do not invent a need or erase carry.
            var response=SuefCapitalDegradationResponse.FromFulfillment(1,1);
            if(readings.Remove(p.Key,out var row))
            {
                if(row.Step.OpeningCapitalMicro!=stock.SurvivingMoneyMicro)
                    throw new InvalidOperationException("Accepted demand capital differs from surviving opening stock.");
                response=row.Response;
            }
            var step=SuefCapitalDegradationResponse.Advance(stock.SurvivingMoneyMicro,response,inertia,
                new(stock.ResidualNumerator,denominator));
            losses.Add(new(p.Key,step.LostCapitalMicro,step.Residual.Numerator));
        }
        if(readings.Count!=0) throw new InvalidOperationException("Maintenance evidence outside surviving opening assets.");
        return ledger.Advance(cycle,before,after,losses);
    }
}
