using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

[Flags]
internal enum SuefAiGrowthTrigger
{
    None=0, FirstAcceptedClose=1, WorkforceChanged=2, LocalEconomicEvent=4,
    AffordabilityChanged=8, PlanningInputsChanged=16, MigrationReserveChanged=32, ProductiveAffordabilityChanged=64, LogisticsAffordabilityChanged=128, NutritionChanged=256
}

internal sealed record SuefAiGrowthPlanningResult(SuefAiGrowthTrigger Triggers,
    SuefAiGrowthAssessment? Assessment,SuefMarginalMigrationAssessment? MigrationCandidate=null,SuefAiProductiveCandidate? ProductiveCandidate=null,SuefAiLogisticsCandidate? LogisticsCandidate=null)
{
    internal SuefFounderStep? SelectedMigration=>MigrationCandidate is { Score: { } score } candidate &&
        Assessment?.Preferred?.Quote==score.Quote?candidate.Step:null;
    internal SuefAiProductiveCandidate? SelectedProductive=>ProductiveCandidate is { } candidate &&
        Assessment?.Preferred?.Quote==candidate.Score.Quote?candidate:null;
    internal SuefAiLogisticsCandidate? SelectedLogistics=>LogisticsCandidate is { } candidate &&
        Assessment?.Preferred?.Quote==candidate.Score.Quote?candidate:null;
}

/// <summary>Read only accepted openings and existing economic event evidence.
/// A cheap eligibility/economic-signature check precedes the H7 marginal
/// estimate; no new market, lottery, canonical counter or stale draft cache.
/// The trusted orchestration caller reports changes to its own alternative
/// estimates or decision parameters, not invented physical dirty nodes.</summary>
internal static class SuefAiGrowthEventGate
{
    internal static SuefAiGrowthTrigger Detect(WorldState opening,WorldState? prior,
        SuefFirstEconomicPublication? accepted,CivilizationId owner,
        SuefPurchasedGrowthPricePolicy price,BigInteger reserve,bool planningInputsChanged,bool compareMigration=false,ulong productiveMoneyMicro=0UL,ulong logisticsMoneyMicro=0UL,uint? nutritionThresholdBasisPoints=null)
    {
        if(accepted is null) return SuefAiGrowthTrigger.None;
        if(!ReferenceEquals(accepted.State,opening))
            throw new ArgumentException("Event evidence must be the current accepted opening.");
        return DetectCore(opening,prior,owner,price,reserve,planningInputsChanged,
            SuefLocalEconomicEvents.AffectedNodes(accepted).Concat(accepted.Witness.MarketEventNodes)
                .Concat(accepted.Witness.LogisticsEventNodes),compareMigration,productiveMoneyMicro,logisticsMoneyMicro,
            nutritionThresholdBasisPoints);
    }

    internal static SuefAiGrowthTrigger DetectCore(WorldState opening,WorldState? prior,
        CivilizationId owner,SuefPurchasedGrowthPricePolicy price,BigInteger reserve,bool planningInputsChanged,
        IEnumerable<PhysicalTacticalTileId> localEvents,bool compareMigration=false,
        ulong productiveMoneyMicro=0,ulong logisticsMoneyMicro=0,uint? nutritionThresholdBasisPoints=null)
    {
        var result=planningInputsChanged?SuefAiGrowthTrigger.PlanningInputsChanged:SuefAiGrowthTrigger.None;
        if(prior is null) return result|SuefAiGrowthTrigger.FirstAcceptedClose;

        var before=prior.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value)
            .Select(w=>(w.Id,w.TacticalTileId,w.Activity,w.Occupation,w.Commodity,w.DemandMultiplierMicro)).ToArray();
        var after=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value)
            .Select(w=>(w.Id,w.TacticalTileId,w.Activity,w.Occupation,w.Commodity,w.DemandMultiplierMicro)).ToArray();
        if(!before.SequenceEqual(after) ||
            prior.EdgeTravels.Pending.Any(p=>p.Owner==owner)!=opening.EdgeTravels.Pending.Any(p=>p.Owner==owner))
            result|=SuefAiGrowthTrigger.WorkforceChanged;

        // Use only accepted prior/current H of continuing own workers.
        // The existing explicit market threshold is reused, not a new
        // calibration. With no threshold, only zero crossings trigger.
        // Workforce changes already cover births/removals.
        if(prior.HumanEfficiency is { AppliesToProduction:true } oldH &&
            opening.HumanEfficiency is { AppliesToProduction:true } newH)
        {
            var oldPeople=prior.Workers.Workers.Where(w=>w.Owner==owner).ToDictionary(w=>w.Id);
            foreach(var worker in opening.Workers.Workers.Where(w=>w.Owner==owner))
            {
                if(!oldPeople.TryGetValue(worker.Id,out var oldWorker)) continue;
                if(MaterialNutritionChange(oldH.ReadProductionEfficiency(oldWorker,prior.Treasury.LastSettledEconomicCycleOrdinal),
                    newH.ReadProductionEfficiency(worker,opening.Treasury.LastSettledEconomicCycleOrdinal),
                    nutritionThresholdBasisPoints))
                {
                    result|=SuefAiGrowthTrigger.NutritionChanged;
                    break;
                }
            }
        }

        // Conservative owner footprint: any current or preceding worker
        // node, including travel origins. No scan of undiscovered geography.
        var nodes=before.Concat(after).Where(w=>w.TacticalTileId.HasValue)
            .Select(w=>w.TacticalTileId!.Value).ToHashSet();
        if(localEvents.Any(nodes.Contains))
            result|=SuefAiGrowthTrigger.LocalEconomicEvent;

        bool Affordable(WorldState state)
        {
            if(!state.Treasury.HasClosedEconomicCycle || !state.PurchasedDemography.IsInitialized) return false;
            var spendable=BigInteger.Max(BigInteger.Zero,state.Treasury.Get(owner).CashScaled-reserve);
            return price.QuoteBatchWithinBudget(state.PurchasedDemography.Get(owner),1UL,
                spendable/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro).HasValue;
        }
        if(Affordable(prior)!=Affordable(opening)) result|=SuefAiGrowthTrigger.AffordabilityChanged;
        bool ReserveSatisfied(WorldState state)=>state.Treasury.HasClosedEconomicCycle &&
            state.Treasury.Get(owner).CashScaled>=reserve;
        if(compareMigration && ReserveSatisfied(prior)!=ReserveSatisfied(opening))
            result|=SuefAiGrowthTrigger.MigrationReserveChanged;
        bool CanFund(WorldState state,ulong money)=>state.Treasury.HasClosedEconomicCycle &&
            state.Treasury.Get(owner).CashScaled-reserve>=GlobalArenaMoneyScale.FromMoneyMicro(money);
        if(productiveMoneyMicro>0UL && CanFund(prior,productiveMoneyMicro)!=CanFund(opening,productiveMoneyMicro))
            result|=SuefAiGrowthTrigger.ProductiveAffordabilityChanged;
        if(logisticsMoneyMicro>0UL && CanFund(prior,logisticsMoneyMicro)!=CanFund(opening,logisticsMoneyMicro))
            result|=SuefAiGrowthTrigger.LogisticsAffordabilityChanged;
        return result;
    }

    internal static bool MaterialNutritionChange(BigInteger before,BigInteger after,uint? thresholdBasisPoints)
    {
        if(before==after) return false;
        if(before.IsZero || after.IsZero) return true;
        return thresholdBasisPoints is { } threshold && threshold>0U &&
            BigInteger.Abs(after-before)*10_000U>=before*threshold;
    }
}
