using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileGrowthCohort(PhysicalTacticalTileId Node,CommodityId Item,
    BigInteger InheritedH,int ParentCount,ulong BaselineOutputMicro,ulong ExpandedOutputMicro,
    BigInteger IncrementalReceiptScaled,BigInteger? AdditionalMaintenanceScaled)
{
    internal IReadOnlyList<SuefTileMaintenanceDelta> Maintenance {get;init;}=Array.Empty<SuefTileMaintenanceDelta>();
    internal BigInteger? IncrementalResultScaled=>AdditionalMaintenanceScaled is { } cost?
        IncrementalReceiptScaled-cost:null;
}

/// <summary>Conditional purchase estimate over the complete uniform
/// parent lottery, not the sampled outcome. No new workers, cash debit,
/// market solve or nutrition close during evaluation.</summary>
internal sealed class SuefTileGrowthEstimate
{
    private readonly SuefConsecutiveEconomicSession? _session;
    private readonly SuefRecomposedFirstPublication? _recomposed;
    private readonly WorldState _opening;
    internal SuefAiGrowthEvidence Evidence {get;}
    internal CivilizationId Owner {get;}
    internal int ParentCount {get;}
    internal BigInteger? PurchaseCostScaled {get;}
    internal IReadOnlyList<SuefTileGrowthCohort> Cohorts {get;}
    internal BigInteger? ExpectedIncrementalScaled {get;}
    internal FoundationEconomicOpportunityScore? Score {get;}
    internal bool IsCurrent=>ReferenceEquals(_session?.Current??_recomposed?.State,_opening);
    internal bool Improving=>IsCurrent&&Score is { } score&&score.IncrementalMoneyNumerator.Sign>0;

    private SuefTileGrowthEstimate(SuefConsecutiveEconomicSession? session,WorldState opening,
        CivilizationId owner,SuefAiGrowthEvidence evidence,int parents=0,BigInteger? cost=null,
        SuefTileGrowthCohort[]? cohorts=null,BigInteger? expected=null,FoundationEconomicOpportunityScore? score=null,SuefRecomposedFirstPublication? recomposed=null)
    {
        _session=session;_recomposed=recomposed;_opening=opening;Owner=owner;Evidence=evidence;ParentCount=parents;
        PurchaseCostScaled=cost;Cohorts=Array.AsReadOnly(cohorts??Array.Empty<SuefTileGrowthCohort>());
        ExpectedIncrementalScaled=expected;Score=score;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(_session,session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale tile growth estimate.");
    }

    internal void RequireMatches(SuefRecomposedFirstPublication publication)
    {
        if(!ReferenceEquals(_recomposed,publication)||!IsCurrent)
            throw new InvalidOperationException("Foreign recomposed tile growth estimate.");
    }

    internal static SuefTileGrowthEstimate Prepare(SuefConsecutiveEconomicSession session,
        FoundationActivityCommodityDemandPolicy demand,CivilizationId owner,ulong horizonMicro,
        BigInteger minimumCashScaled,int maxCohorts)
    {
        var opening=session.Current;var prior=session.LatestAccepted;var provider=session.CurrentProvider;
        if(!opening.Civilizations.Civilizations.Contains(owner)||horizonMicro==0UL||
            minimumCashScaled.Sign<0||maxCohorts<=0)
            throw new ArgumentException("Require owner, horizon, reserve and positive cohort limit.");
        SuefTileGrowthEstimate Missing(SuefAiGrowthEvidence reason,int parents=0,BigInteger? cost=null)
            =>new(session,opening,owner,reason,parents,cost);
        if(!session.TileProductivity||session.TileSpecialization is null||provider.PurchasedGrowth is null||
            provider.PrimaryProduction is not { } primary||provider.MilitaryUnits is not null||
            provider.Electrical is not null||provider.IndustrialWorkMoneyMicro.HasValue||
            !provider.SettleExperimentalMaintenance||provider.InventoryDemand is null||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
        if(prior is null||!ReferenceEquals(prior.State,opening))
            return Missing(SuefAiGrowthEvidence.NoAcceptedClose);
        if(!opening.PurchasedDemography.IsInitialized||prior.Maintenance is null)
            return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
        primary.Require(opening,demand);
        var parents=SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner);
        if(parents.Length==0)return Missing(SuefAiGrowthEvidence.NoEligibleParent);
        var budget=session.PreviewGrowthBudget(owner);
        if(budget.EligibleWorkerCount!=parents.Length)
            throw new InvalidOperationException("Stationary lottery pool differs from native purchase budget.");
        if(budget.MaximumPurchasableQuantity==0UL||
            budget.Quote(1UL).RemainingCashScaled<minimumCashScaled)
            return Missing(SuefAiGrowthEvidence.InsufficientCash,parents.Length);
        var cost=budget.Quote(1UL).PendingMoneyMicro*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        return PrepareCore(session,null,opening,demand,owner,horizonMicro,maxCohorts,cost,parents,primary,
            session.TileSpecialization,
            ()=>SuefInstalledDemand.Project(opening,provider,provider.InventoryDemand).Demand,
            SuefTileOpportunityAccounting.From(prior,provider.SettleExperimentalMaintenance),
            SuefMarketSignals.From(prior.Witness.Demand,prior.Witness.Supply,prior.Witness.Lines),
            ()=>ReferenceEquals(opening,session.Current)&&ReferenceEquals(prior,session.LatestAccepted));
    }

    internal static SuefTileGrowthEstimate PrepareRecomposed(SuefRecomposedFirstPublication accepted,
        SuefRecomposedCalendarProvider provider,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,ulong horizonMicro,BigInteger minimumCashScaled,int maxCohorts)
    {
        var opening=accepted.State;
        if(!opening.Civilizations.Civilizations.Contains(owner)||horizonMicro==0UL||
            minimumCashScaled.Sign<0||maxCohorts<=0)
            throw new ArgumentException("Require owner, horizon, reserve and positive cohort limit.");
        SuefTileGrowthEstimate Missing(SuefAiGrowthEvidence reason,int parents=0)
            =>new(null,opening,owner,reason,parents,recomposed:accepted);
        if(opening.WorldBinding!=provider.Binding||provider.PurchasedGrowth is not { } price||
            !provider.SettleMaintenance||provider.InventoryDemand is null||accepted.Maintenance is null||
            !opening.PurchasedDemography.IsInitialized||opening.EdgeTravels.Pending.Count!=0||
            opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            opening.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
        provider.Primary.Require(opening,demand);
        var parents=SuefPurchasedGrowthAdmission.EligibleParentsRecomposed(opening,provider.World,owner);
        if(parents.Length==0)return Missing(SuefAiGrowthEvidence.NoEligibleParent);
        var cash=BigInteger.Max(BigInteger.Zero,opening.Treasury.Get(owner).CashScaled-minimumCashScaled);
        var money=price.QuoteBatchWithinBudget(opening.PurchasedDemography.Get(owner),1UL,
            cash/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        if(money is null)return Missing(SuefAiGrowthEvidence.InsufficientCash,parents.Length);
        var cost=money.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro;
        return PrepareCore(null,accepted,opening,demand,owner,horizonMicro,maxCohorts,cost,parents,
            provider.Primary,accepted.Specialization,()=>provider.ReadInstalled(opening)!.Demand,
            new SuefTileOpportunityAccounting(true,accepted.Maintenance.Buckets),
            SuefMarketSignals.From(accepted.Close.Physical.Market.DemandByCivilization,
                accepted.Close.Physical.Market.SupplyLots,accepted.Close.Economic.Result.Accounting.Lines),
            ()=>ReferenceEquals(opening,accepted.State));
    }

    private static SuefTileGrowthEstimate PrepareCore(SuefConsecutiveEconomicSession? session,
        SuefRecomposedFirstPublication? recomposed,WorldState opening,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,ulong horizonMicro,int maxCohorts,BigInteger cost,SuefGrowthParent[] parents,
        SuefPrimaryProduction primary,FoundationTileSpecializationState specialization,
        Func<IReadOnlyList<FoundationPhysicalPresenceDemand>> readInstalled,SuefTileOpportunityAccounting accounting,
        SuefMarketSignals signals,Func<bool> isCurrent)
    {
        SuefTileGrowthEstimate Missing(SuefAiGrowthEvidence reason,int count,BigInteger amount)
            =>new(session,opening,owner,reason,count,amount,recomposed:recomposed);
        var people=opening.Workers.Workers.ToDictionary(w=>w.Id);
        var byNode=people.Values.ToLookup(w=>w.TacticalTileId!.Value);
        const ulong whole=FoundationTileProductivityLaw.Whole;
        BigInteger H(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is {AppliesToProduction:true} ledger?
            ledger.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):whole;
        BigInteger ChildH(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is
            {AppliesToProduction:true,InheritsNewbornEfficiency:true}?H(w):whole;
        // Preserve probability mass per worker, not per distinct node/H.
        var groups=parents.GroupBy(p=>(p.Node,H:ChildH(people[p.Worker])))
            .OrderBy(g=>g.Key.Node.FineStrategicCellId.Value).ThenBy(g=>g.Key.H).ToArray();
        if(groups.Length>maxCohorts)
            return Missing(SuefAiGrowthEvidence.NodeBudgetExceeded,parents.Length,cost);
        var nodes=groups.Select(g=>g.Key.Node).Distinct().ToArray();
        var selections=new Dictionary<PhysicalTacticalTileId,FoundationTileSpecialization>();
        foreach(var node in nodes)
        {
            var residents=byNode[node].ToArray();
            var active=specialization.Read(node);
            // Do not silently remove unpriced birthplaces or inspect
            // foreign production. Empty/unresolved activities are a
            // later extension of the ordinary-entry counterfactual.
            if(active is null||residents.Any(w=>w.Owner!=owner)||
                !residents.Any(w=>w.Activity==PhysicalWorkerActivity.Producing)||
                residents.Any(w=>w.Activity==PhysicalWorkerActivity.Producing&&
                    (w.Commodity!=active.Item||w.Occupation!=active.Occupation)))
                return Missing(SuefAiGrowthEvidence.UnsupportedProfile,parents.Length,cost);
            selections.Add(node,active);
        }
        var childDemand=demand.Commodities.ToDictionary(item=>item,item=>
        {
            var rates=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(rates.Length!=1)throw new InvalidOperationException("Require occupation-independent newborn demand.");
            return rates[0];
        });
        var installed=readInstalled().ToLookup(r=>r.Node);
        var results=new List<SuefTileGrowthCohort>();
        foreach(var nodeGroup in groups.GroupBy(g=>g.Key.Node))
        {
            var node=nodeGroup.Key;var active=selections[node];var residents=byNode[node].ToArray();
            var input=primary.TileProductivityInputs(opening,owner,node,active.Occupation,active.Item);
            BigInteger n=(BigInteger)residents.Length*whole;
            BigInteger effort=residents.Aggregate(BigInteger.Zero,(sum,w)=>sum+whole*H(w));
            ulong Output(BigInteger labor,BigInteger work)=>checked((ulong)
                FoundationTileProductivityLaw.EffectiveOutputMicro(input.Natural,labor,input.Surviving,input.Reference,work));
            var need=SuefTileOrdinaryAllocation.Need(demand,residents,installed[node]);
            ulong baseline=Output(n,effort);
            BigInteger Receipt(ulong q,ulong d)=>SuefTileOpportunityAccounting.Receipt(signals,owner,node,active.Item,d,q);
            var before=Receipt(baseline,need[active.Item]);
            // Same realized maintenance basis as capital and migration.
            // Keep unmet physical demand visible independently of debit.
            var changes=Array.AsReadOnly(childDemand.Where(p=>p.Value>0UL).OrderBy(p=>p.Key.Value)
                .Select(p=>accounting.Maintenance(owner,node,p.Key,p.Value)).ToArray());
            var maintenance=SuefTileOpportunityAccounting.Total(changes);
            foreach(var cohort in nodeGroup)
            {
                ulong expanded=Output(n+whole,effort+whole*cohort.Key.H);
                var gain=Receipt(expanded,checked(need[active.Item]+childDemand[active.Item]))-before;
                results.Add(new SuefTileGrowthCohort(node,active.Item,cohort.Key.H,cohort.Count(),baseline,expanded,gain,maintenance)
                    {Maintenance=changes});
            }
        }
        if(results.Sum(r=>r.ParentCount)!=parents.Length||results.Count>maxCohorts||
            !isCurrent())
            throw new InvalidOperationException("Growth estimate violated opening, lottery weight or budget.");
        BigInteger? expected=results.All(r=>r.IncrementalResultScaled.HasValue)?
            SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(results.Select(r=>(r.ParentCount,r.IncrementalResultScaled!.Value))):null;
        // Purchases are published after the economic close, so the first
        // productive contribution can only occur in the next turn.
        var score=expected.HasValue?FoundationEconomicOpportunityComparison.Evaluate(new(
            FoundationEconomicOpportunityKind.DemographicGrowth,owner.Value,whole,cost,
            BigInteger.Zero,expected.Value),horizonMicro):null;
        return new(session,opening,owner,SuefAiGrowthEvidence.CompleteConditional,
            parents.Length,cost,results.ToArray(),expected,score,recomposed);
    }
}
