using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Exact, bounded reference evaluator for future local action screening.
// Internal laboratory only: a whole-market replay can use knowledge the
// player does not have. Never expose this as a live HUD forecast or use
// it to publish a turn. No automatic choice, weights or ranking.
internal static class SuefMarginalActionOracle
{
    internal const int MaximumAlternatives=4;
    internal sealed record Outcome(WorldStateHash Hash,SuefOwnCloseReport Report,
        BigInteger CashChange,BigInteger Investment,BigInteger GrowthDebit,
        IReadOnlyList<WorkerEfficiency> Efficiency);
    internal sealed record WorkerEfficiency(PhysicalWorkerId Worker,BigInteger EfficiencyMicro);
    internal sealed record CommodityDelta(CommodityId Item,BigInteger GoodsMicro,
        BigInteger GrossScaled,BigInteger NetScaled);
    internal sealed record WorkerDelta(PhysicalWorkerId Worker,BigInteger EfficiencyMicro);
    internal sealed record Alternative(SuefWorkerContextChoice Choice,Outcome Result,
        BigInteger CashDelta,BigInteger CreditDelta,BigInteger FreightAndTollDelta,
        BigInteger MaintenanceDelta,BigInteger InvestmentDelta,BigInteger GrowthDebitDelta,
        BigInteger OperatingDelta,IReadOnlyList<CommodityDelta> Sales,
        IReadOnlyList<WorkerDelta> Efficiency);
    internal sealed record Reading(WorldStateHash Opening,CivilizationId Owner,Outcome Baseline,
        IReadOnlyList<Alternative> Alternatives);

    // Same accepted opening, one close, all other native intentions
    // unchanged. This first reference compares contextual choices on
    // ONE stationary worker, including construction and road work.
    // No host-carried orders, additional purchases or moves in this
    // particular scenario. A construction close is not its lifetime ROI.
    internal static Reading Compare(SuefProvinceStationaryPublication opening,CivilizationId owner,
        PhysicalWorkerId worker,IEnumerable<SuefWorkerContextChoice> alternatives)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(alternatives);
        var choices=alternatives.Take(MaximumAlternatives+1).ToArray();
        if(choices.Length==0||choices.Length>MaximumAlternatives||
            choices.Distinct().Count()!=choices.Length||
            !opening.State.Workers.Workers.Any(w=>w.Owner==owner&&w.Id==worker))
            throw new ArgumentException("Require one owned worker and a bounded distinct action set.");
        var allowed=opening.WorkerContextChoices(owner,worker);
        if(choices.Any(c=>c is null||c.Worker!=worker||!c.Affordable||!allowed.Contains(c)))
            throw new ArgumentException("Require current affordable contextual actions.");
        var hash=opening.Hash;
        var baseline=Read(opening,opening.Advance(),owner);
        var rows=new List<Alternative>();
        foreach(var choice in choices)
        {
            // Both branches use actual canonical authorization, elapsed
            // work, market formation and maintenance. Invariant failures
            // propagate; never turn a failed settlement into zero benefit.
            var result=Read(opening,opening.AdvanceWorkerContext(owner,choice),owner);
            var a=baseline.Report;var b=result.Report;
            var cash=result.CashChange-baseline.CashChange;
            var credit=b.Close.CreditScaled-a.Close.CreditScaled;
            var maintenance=b.BookedMaintenanceScaled-a.BookedMaintenanceScaled;
            var investment=result.Investment-baseline.Investment;
            var growth=result.GrowthDebit-baseline.GrowthDebit;
            var operating=b.OperatingResultScaled-a.OperatingResultScaled;
            if(cash!=operating-investment-growth||operating!=credit-maintenance)
                throw new InvalidOperationException("Marginal finance does not reconcile.");
            var oldSales=a.Sales.ToDictionary(s=>s.Commodity);
            var newSales=b.Sales.ToDictionary(s=>s.Commodity);
            var sales=oldSales.Keys.Concat(newSales.Keys).Distinct().OrderBy(i=>i.Value).Select(item=>{
                var before=oldSales.GetValueOrDefault(item);var after=newSales.GetValueOrDefault(item);
                return new CommodityDelta(item,(after?.SoldMicro??0)-(before?.SoldMicro??0),
                    (after?.GrossScaled??0)-(before?.GrossScaled??0),(after?.NetScaled??0)-(before?.NetScaled??0));
            }).ToArray();
            var oldH=baseline.Efficiency.ToDictionary(w=>w.Worker);
            if(!oldH.Keys.ToHashSet().SetEquals(result.Efficiency.Select(w=>w.Worker)))
                throw new InvalidOperationException("Require matched nutrition census for this one-action comparison.");
            var efficiency=result.Efficiency.Select(w=>new WorkerDelta(w.Worker,
                w.EfficiencyMicro-oldH[w.Worker].EfficiencyMicro)).ToArray();
            rows.Add(new(choice,result,cash,credit,b.Close.FreightAndTollScaled-a.Close.FreightAndTollScaled,
                maintenance,investment,growth,operating,Array.AsReadOnly(sales),Array.AsReadOnly(efficiency)));
        }
        if(opening.Hash!=hash||new CanonicalWorldStateHasher().Compute(opening.State)!=hash)
            throw new InvalidOperationException("Marginal evaluation mutated the accepted opening.");
        return new(hash,owner,baseline,rows.AsReadOnly());
    }

    internal static Outcome Read(SuefProvinceStationaryPublication opening,SuefProvinceStationaryPublication result,
        CivilizationId owner)
    {
        var previous=opening.State.Treasury.Get(owner);
        var report=SuefOwnEconomicReading.Report(result,owner);
        var close=report.Close;
        if(close.Turn!=checked(opening.State.Revision+1))throw new InvalidOperationException("Require one close.");
        var investment=close.InvestmentTotalScaled-previous.TotalInfrastructureInvestmentScaled;
        var growth=close.GrowthDebitsTotalScaled-previous.TotalDemographicPurchaseDebitsScaled;
        var maintenance=close.MaintenanceTotalScaled-previous.TotalSuefMaintenanceDebitsScaled;
        var cash=close.CashScaled-previous.CashScaled;
        if(investment.Sign<0||growth.Sign<0||maintenance!=report.BookedMaintenanceScaled||
            cash!=report.OperatingResultScaled-investment-growth)
            throw new InvalidOperationException("Counterfactual cash does not reconcile.");
        var efficiency=result.State.HumanEfficiency?.Records.Where(r=>r.Owner==owner).OrderBy(r=>r.Worker.Value)
            .Select(r=>new WorkerEfficiency(r.Worker,r.EfficiencyMicro)).ToArray()??Array.Empty<WorkerEfficiency>();
        return new(result.Hash,report,cash,investment,growth,Array.AsReadOnly(efficiency));
    }
}
