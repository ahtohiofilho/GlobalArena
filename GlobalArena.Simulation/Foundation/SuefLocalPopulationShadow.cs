using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefLocalPopulationEvidence
{
    CompleteConditional,NoAcceptedClose,UnsupportedProfile,NoEligibleParent,
    MultipleNodes,NonStationaryEvidence,SharedNode,NonLocalReceipts,WorkBudgetExceeded
}

internal sealed record SuefLocalPopulationReading(SuefLocalPopulationEvidence Evidence,
    SuefLocalGrowthPopulationForecastResult? Forecast,FoundationEconomicOpportunityQuote? Quote);

// Native-input shadow for the detached population forecast. Read-only;
// no change to existing V3 requests, event gate, draft or settlement.
// Every possible parent must be represented, or the quote is absent.
internal static class SuefLocalPopulationShadow
{
    internal static SuefLocalPopulationReading Read(SuefConsecutiveEconomicSession session,
        FoundationActivityCommodityDemandPolicy demand,CivilizationId owner,long maxWorkerEvaluations)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(demand);
        var opening=session.Current;
        var previous=session.LatestAccepted;
        var provider=session.CurrentProvider;
        SuefLocalPopulationReading Missing(SuefLocalPopulationEvidence why)=>new(why,null,null);
        if(!opening.Civilizations.Civilizations.Contains(owner) || maxWorkerEvaluations<=0)
            throw new ArgumentException("Require a real owner and positive work budget.");
        if(previous is null || !ReferenceEquals(previous.State,opening))
            return Missing(SuefLocalPopulationEvidence.NoAcceptedClose);
        if(provider.InventoryDemand is not { } inventory || !provider.SettleExperimentalMaintenance ||
            !provider.AutomaticIdleAllocation || provider.PrimaryProduction is not { } primary ||
            provider.PurchasedGrowth is not { } price ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition)
            return Missing(SuefLocalPopulationEvidence.UnsupportedProfile);
        var people=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        var parents=SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner);
        if(parents.Length==0) return Missing(SuefLocalPopulationEvidence.NoEligibleParent);
        if(!parents.Select(p=>p.Worker).ToHashSet().SetEquals(people.Select(w=>w.Id)) ||
            people.Any(w=>!w.TacticalTileId.HasValue || w.Activity!=PhysicalWorkerActivity.Producing ||
                w.Occupation is null || w.Occupation!=SuefLocalGrowthSurplus.Role(w.Commodity)) ||
            opening.EdgeTravels.Pending.Any(p=>p.Owner==owner))
            return Missing(SuefLocalPopulationEvidence.NonStationaryEvidence);
        var nodes=people.Select(w=>w.TacticalTileId!.Value).Distinct().ToArray();
        if(nodes.Length!=1) return Missing(SuefLocalPopulationEvidence.MultipleNodes);
        var node=nodes[0];
        var ownIds=people.Select(w=>w.Id).ToHashSet();
        if(opening.Workers.Workers.Any(w=>w.Owner!=owner && w.TacticalTileId==node) ||
            previous.Witness.Timeline.Any(s=>s.Node==node && !ownIds.Contains(s.Worker)))
            return Missing(SuefLocalPopulationEvidence.SharedNode);
        foreach(var worker in people)
        {
            var history=previous.Witness.Timeline.Where(s=>s.Worker==worker.Id).ToArray();
            if(history.Length==0 || history.Any(s=>s.Node!=node || s.Activity!=PhysicalWorkerActivity.Producing) ||
                history.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))!=1_000_000UL)
                return Missing(SuefLocalPopulationEvidence.NonStationaryEvidence);
        }
        if(previous.Witness.Lines.Any(l=>(l.Seller==owner || l.Buyer==owner || l.SourceTile==node || l.BuyerTile==node) &&
            (l.Seller!=owner || l.Buyer!=owner || l.SourceTile!=node || l.BuyerTile!=node ||
                l.PhysicalFreightScaled.Sign!=0 || l.ExternalTollsScaled.Sign!=0)))
            return Missing(SuefLocalPopulationEvidence.NonLocalReceipts);
        // No unsupported projection of commissioning or capital loss.
        if(opening.Constructions.Projects.Any(p=>p.Investor==owner) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>p.Investor==owner))
            return Missing(SuefLocalPopulationEvidence.UnsupportedProfile);
        var installed=SuefInstalledDemand.Project(opening,provider,inventory).Demand;
        if(installed.Any(d=>d.Owner==owner || d.Node==node))
            return Missing(SuefLocalPopulationEvidence.UnsupportedProfile);
        primary.Require(opening,demand);
        var residents=people.Select(w=>new SuefLocalGrowthResident(w.Id,w.Commodity,
            nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal))).ToArray();
        var rows=new List<SuefLocalGrowthCommodity>();
        var choices=new List<SuefLocalGrowthChoice>();
        foreach(var item in demand.Commodities.OrderBy(i=>i.Value))
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL)
                return Missing(SuefLocalPopulationEvidence.UnsupportedProfile);
            var role=SuefLocalGrowthSurplus.Role(item);
            ulong output=primary.QuoteWithCapital(opening,owner,node,role,item).WholeTurnOutput;
            ulong goods=residents.Where(w=>w.Item==item).Aggregate(0UL,(sum,w)=>checked(sum+(ulong)
                FoundationRootNutritionFixedPoint.ProjectGoods(output,1_000_000UL,w.EfficiencyMicro)));
            ulong ownDemand=people.Aggregate(0UL,(sum,w)=>checked(sum+(ulong)
                ((UInt128)w.DemandMultiplierMicro*values[0]/1_000_000U)));
            if(ownDemand==0UL) return Missing(SuefLocalPopulationEvidence.UnsupportedProfile);
            rows.Add(new(item,ownDemand,0UL,values[0],goods));
            choices.Add(new(role,item,output));
        }
        // Use a hypothetical identity after all current workers; no lottery
        // or reservation. Other owners' possible newborn IDs are not inferred.
        var newborn=new PhysicalWorkerId(checked(opening.Workers.Workers.Max(w=>w.Id.Value)+1UL));
        // Match the explicit bound policy, not the default V3 gross
        // objective. This is conditional on the native node remaining
        // eligible in both closes, including shared budget availability.
        bool nutritionAware=provider.LocalNutritionAllocationBudget.HasValue;
        if(provider.LocalNutritionAllocationBudget is { } allocationBudget &&
            (rows.Count!=20 || SuefLocalNutritionAllocation.RequiredWork(people.Length+1,
                rows.Count,people.Length+1)>allocationBudget))
            return Missing(SuefLocalPopulationEvidence.WorkBudgetExceeded);
        var forecast=SuefLocalGrowthPopulationForecast.TryForecast(rows,choices,residents,newborn,
            nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator,maxWorkerEvaluations,nutritionAware);
        if(forecast is null) return Missing(SuefLocalPopulationEvidence.WorkBudgetExceeded);
        // The assessment is independent of current affordability. Quote
        // only when a real current pre-sale budget covers the next purchase.
        // No artificial cash, no unbounded exponential price materialization.
        var cash=BigInteger.Max(BigInteger.Zero,opening.Treasury.Get(owner).CashScaled);
        var account=opening.PurchasedDemography.Get(owner);
        var money=price.QuoteBatchWithinBudget(account,1UL,cash/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        FoundationEconomicOpportunityQuote? quote=money is null?null:new(
            FoundationEconomicOpportunityKind.DemographicGrowth,owner.Value,1_000_000UL,
            money.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,BigInteger.Zero,forecast.MinimumExpectedScaled);
        return new(SuefLocalPopulationEvidence.CompleteConditional,forecast,quote);
    }
}
