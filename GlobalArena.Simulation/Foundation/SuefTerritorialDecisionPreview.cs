using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefTerritorialDecisionStatus
{
    Unavailable, ConditionalDominance, NoImprovement, Tradeoff
}
internal sealed record SuefTerritorialDecisionCase(BigInteger? TwoCloseContributionScaled,
    IReadOnlyList<SuefLocalGrowthDiet> NextDiets,bool UnobservedLocalRetention);
internal sealed record SuefTerritorialDecisionOption(CommodityId? Item,
    SuefTerritorialDecisionCase Continuity,SuefTerritorialDecisionCase Stress,
    BigInteger? ContinuityGainScaled,BigInteger? StressGainScaled,
    SuefTerritorialDecisionStatus Status);
internal sealed record SuefTerritorialDecisionReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialDecisionOption> Options,int QuoteCount);

// Conditional evidence, not a policy. Keep monetary and per-worker H
// outcomes separate; no arbitrary conversion, quota or forced switch.
// The second close reuses frozen observed prices/flows and technical stock.
internal static class SuefTerritorialDecisionPreview
{
    internal static SuefTerritorialDecisionReading Compare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,uint stressRetention)
    {
        var financial=SuefTerritorialFinancialPreview.Compare(session,owner,node,worker,maxQuotes,stressRetention);
        var access=financial.Access;
        if(financial.SourceCycle!=access.SourceCycle ||
            !financial.Options.Select(o=>o.Item).SequenceEqual(access.Options.Select(o=>o.Item)))
            throw new InvalidOperationException("Require matched financial and nutritional alternatives.");
        var demand=access.DemandReference.ToDictionary(d=>d.Item,d=>d.DemandMicro);
        SuefTerritorialDecisionCase Evaluate(SuefTerritorialFinancialCase first,SuefTerritorialAccessCase a)
        {
            var supply=a.NextProduction.GroupBy(w=>w.Item).ToDictionary(g=>g.Key,
                g=>g.Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro)));
            var next=new SuefTerritorialFinancialCase(financial.Observations.Select(o=>
                SuefTerritorialFinancialPreview.Project(o,demand[o.Item],supply.GetValueOrDefault(o.Item),
                    a.ExternalRetentionBasisPoints)).ToArray());
            return new(first.OperatingContributionScaled+next.OperatingContributionScaled,
                a.Diets,first.Goods.Concat(next.Goods).Any(g=>g.UnobservedLocalRetention));
        }
        var cases=financial.Options.Zip(access.Options,(f,a)=>
            (f.Item,Continuity:Evaluate(f.Continuity,a.Continuity),Stress:Evaluate(f.Stress,a.Stress))).ToArray();
        var baseline=cases.First();
        var results=cases.Select(c=>Read(c.Item,baseline.Continuity,baseline.Stress,c.Continuity,c.Stress)).ToArray();
        return new(financial.SourceCycle,Array.AsReadOnly(results),financial.QuoteCount);
    }

    // A Pareto diagnostic over BOTH matched scenarios. Unavailable prices
    // propagate; any genuine gain paired with a loss is a tradeoff.
    // Conditional dominance is not a recommendation or a guarantee.
    internal static SuefTerritorialDecisionOption Read(CommodityId? item,
        SuefTerritorialDecisionCase baselineContinuity,SuefTerritorialDecisionCase baselineStress,
        SuefTerritorialDecisionCase continuity,SuefTerritorialDecisionCase stress)
    {
        var gain=continuity.TwoCloseContributionScaled-baselineContinuity.TwoCloseContributionScaled;
        var stressed=stress.TwoCloseContributionScaled-baselineStress.TwoCloseContributionScaled;
        var changes=new List<int>();
        void DietChanges(SuefTerritorialDecisionCase before,SuefTerritorialDecisionCase after)
        {
            var old=before.NextDiets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            var next=after.NextDiets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            if(old.Count==0 || !old.Keys.ToHashSet().SetEquals(next.Keys) ||
                old.Values.Concat(next.Values).Any(h=>h.Sign<0))
                throw new ArgumentException("Require matched nonnegative worker nutrition evidence.");
            foreach(var id in old.Keys)changes.Add(next[id].CompareTo(old[id]));
        }
        DietChanges(baselineContinuity,continuity);
        DietChanges(baselineStress,stress);
        if(!gain.HasValue || !stressed.HasValue)
            return new(item,continuity,stress,gain,stressed,SuefTerritorialDecisionStatus.Unavailable);
        changes.Add(gain.Value.Sign);changes.Add(stressed.Value.Sign);
        bool improves=changes.Any(c=>c>0),worsens=changes.Any(c=>c<0);
        var status=improves?(worsens?SuefTerritorialDecisionStatus.Tradeoff:
            SuefTerritorialDecisionStatus.ConditionalDominance):SuefTerritorialDecisionStatus.NoImprovement;
        return new(item,continuity,stress,gain,stressed,status);
    }
}
