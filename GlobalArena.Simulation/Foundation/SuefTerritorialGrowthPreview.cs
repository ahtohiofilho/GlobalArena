using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialGrowthCohort(PhysicalTacticalTileId Node,BigInteger InheritedH,
    int ParentCount,CommodityId? Item,BigInteger FirstResultScaled,BigInteger SecondResultScaled,
    BigInteger IncrementalScaled,bool IntroducesZeroH);
internal sealed record SuefTerritorialGrowthReading(ulong SourceCycle,int ParentCount,
    BigInteger PurchaseCostScaled,BigInteger BaselineTwoCloseScaled,BigInteger ExpectedIncrementalScaled,
    BigInteger ExpectedNetAfterPurchaseScaled,IReadOnlyList<SuefTerritorialGrowthCohort> Cohorts,
    int QuoteCount,long BuyerChecks,long ReservedBuyerChecks);

// One affordable explicit purchase, no lottery, canonical birth, or order.
// Hold opening paths and surviving stock fixed through a common purchase
// close and two post-purchase closes. Keep incumbent jobs fixed; only the
// hypothetical child may receive an occupation under the existing selector.
internal static class SuefTerritorialGrowthPreview
{
    internal static SuefTerritorialGrowthReading Compare(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,CivilizationId owner,int maxCohorts,int maxQuotes,long maxBuyerChecks)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        if(maxCohorts<=0 || maxQuotes<=0 || maxBuyerChecks<=0)
            throw new ArgumentException("Require positive cohort and work budgets.");
        _=paths.Read(session,owner);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(provider.PurchasedGrowth is null || !opening.PurchasedDemography.IsInitialized ||
            opening.Civilizations.Civilizations.Count!=1 || !opening.Civilizations.Civilizations.Contains(owner))
            throw new InvalidOperationException("Require a purchased-growth territorial opening.");
        var people=opening.Workers.Workers.OrderBy(w=>w.Id.Value).ToArray();
        var parents=SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner);
        if(parents.Length==0 || !parents.Select(p=>p.Worker).ToHashSet().SetEquals(people.Select(w=>w.Id)))
            throw new InvalidOperationException("Require a complete stationary eligible parent pool.");
        var budget=session.PreviewGrowthBudget(owner);
        if(budget.EligibleWorkerCount!=parents.Length || budget.MaximumPurchasableQuantity<1UL)
            throw new InvalidOperationException("Require an affordable purchase from existing cash.");
        var cost=budget.Quote(1UL).PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        var anchor=people[0];
        var node=anchor.TacticalTileId!.Value;
        int quotes=0;
        long checks=0,reserved=0;
        void Debit(SuefTerritorialNetworkReading reading)
        {
            quotes=checked(quotes+reading.QuoteCount);
            checks=checked(checks+reading.BuyerChecks);
            reserved=checked(reserved+reading.BuyerCheckBound);
        }
        var common=SuefTerritorialNetworkPreview.Compare(session,paths,owner,node,anchor.Id,maxQuotes,maxBuyerChecks);
        Debit(common);
        var h=common.Options[0].First.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
        var cohorts=parents.GroupBy(p=>(p.Node,H:h[p.Worker]))
            .OrderBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.H).ToArray();
        if(cohorts.Length>maxCohorts)
            throw new InvalidOperationException("Territorial growth cohort budget exceeded.");
        var control=SuefTerritorialNetworkPreview.CompareFuture(session,paths,owner,node,anchor.Id,
            maxQuotes-quotes,maxBuyerChecks-reserved,h);
        Debit(control);
        var baseline=control.Options[0];
        var hypotheticalId=new PhysicalWorkerId(checked(people.Max(w=>w.Id.Value)+1UL));
        var readings=new List<SuefTerritorialGrowthCohort>();
        foreach(var cohort in cohorts)
        {
            var parent=people.Single(w=>w.Id==cohort.First().Worker);
            var child=new PhysicalWorkerRuntimeRecord(hypotheticalId,owner,parent.CellId,parent.Commodity,
                parent.OutputMicroPerTurn,PhysicalWorkerActivity.Other,1_000_000U,cohort.Key.Node,
                PhysicalWorkerOccupation.Unassigned,cohort.Key.Node);
            var withH=h.ToDictionary(p=>p.Key,p=>p.Value);
            withH.Add(hypotheticalId,cohort.Key.H);
            var alternatives=SuefTerritorialNetworkPreview.CompareFuture(session,paths,owner,cohort.Key.Node,
                hypotheticalId,maxQuotes-quotes,maxBuyerChecks-reserved,withH,child);
            Debit(alternatives);
            var selection=SuefTerritorialSelectionPreview.Select(alternatives,BigInteger.Zero);
            var selected=alternatives.Options.Single(o=>o.Item==selection.Candidate);
            bool NewZero(SuefTerritorialNetworkClose before,SuefTerritorialNetworkClose after)
            {
                var next=after.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
                return before.Diets.Any(d=>d.EfficiencyMicro.Sign>0 && next[d.Worker].IsZero);
            }
            readings.Add(new(cohort.Key.Node,cohort.Key.H,cohort.Count(),selected.Item,
                selected.First.OperatingResultScaled,selected.Second.OperatingResultScaled,
                selected.TwoCloseResultScaled-baseline.TwoCloseResultScaled,
                NewZero(baseline.First,selected.First)||NewZero(baseline.Second,selected.Second)));
        }
        if(readings.Sum(c=>c.ParentCount)!=parents.Length || quotes>maxQuotes || reserved>maxBuyerChecks ||
            checks>reserved || !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Territorial growth forecast violated opening or work bounds.");
        var expected=SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(readings.Select(c=>(c.ParentCount,c.IncrementalScaled)));
        return new(opening.Revision,parents.Length,cost,baseline.TwoCloseResultScaled,expected,expected-cost,
            readings.AsReadOnly(),quotes,checks,reserved);
    }
}
