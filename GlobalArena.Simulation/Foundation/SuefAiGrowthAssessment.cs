using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAiBirthNodeEstimate(PhysicalTacticalTileId Node,int EligibleWorkers,
    PhysicalWorkerOccupation? Occupation,CommodityId? Commodity,BigInteger IncrementalReceiptProxyScaled);
internal enum SuefAiGrowthEvidence { Complete, NoAcceptedClose, InsufficientCash, NoEligibleParent, UnsupportedProfile, NodeBudgetExceeded, CompleteConditional }
internal sealed record SuefAiGrowthAssessment(SuefAiGrowthEvidence Evidence,
    IReadOnlyList<SuefAiBirthNodeEstimate> Nodes,FoundationEconomicOpportunityQuote? GrowthQuote,
    FoundationEconomicOpportunityScore? Preferred,SuefGrowthPurchaseDraft? PurchaseDraft,
    SuefLocalGrowthShadowEvidence? LocalEvidence=null,SuefLocalGrowthForward? LocalForecast=null,
    SuefLocalPopulationEvidence? PopulationEvidence=null,SuefLocalGrowthPopulationForecastResult? PopulationForecast=null)
{
    // One incremental purchase decision at an unchanged opening. No draw,
    // full market solve or speculative choice of birthplace. The alternative
    // quotes must be supplied by trusted planners on the same money basis.
    internal static SuefAiGrowthAssessment Evaluate(SuefConsecutiveEconomicSession session,
        SuefFirstEconomicPublication? previous,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,ulong horizonMicro,BigInteger minimumCashScaled,int maxBirthNodes,
        IEnumerable<FoundationEconomicOpportunityQuote>? alternatives,bool localSurplusGrowth=false)
    {
        var opening=session.Current;
        var provider=session.CurrentProvider;
        if(!opening.Civilizations.Civilizations.Contains(owner) || horizonMicro==0UL ||
            minimumCashScaled.Sign<0 || maxBirthNodes<=0)
            throw new ArgumentException("Explicit owner, horizon, reserve and positive node budget required.");
        var other=alternatives?.ToArray()??Array.Empty<FoundationEconomicOpportunityQuote>();
        if(other.Any(q=>q is null || q.Kind==FoundationEconomicOpportunityKind.DemographicGrowth))
            throw new ArgumentException("Competing quotes cannot inject a growth estimate.");
        var price=provider.PurchasedGrowth??throw new InvalidOperationException("Purchased growth is not enabled.");
        var primary=provider.PrimaryProduction!;
        BigInteger cash=opening.Treasury.HasClosedEconomicCycle?opening.Treasury.Get(owner).CashScaled:BigInteger.Zero;
        var spendable=BigInteger.Max(BigInteger.Zero,cash-minimumCashScaled);
        SuefAiGrowthAssessment Missing(SuefAiGrowthEvidence why)=>new(why,Array.Empty<SuefAiBirthNodeEstimate>(),
            null,FoundationEconomicOpportunityComparison.Choose(other,horizonMicro,spendable),null);
        // Manual territorial purchase admission is compatible; the legacy
        // growth opportunity estimator is not yet aligned with territorial loads.
        if(session.TileProductivity || provider.TerritorialProduction is not null)
            return new(SuefAiGrowthEvidence.UnsupportedProfile,Array.Empty<SuefAiBirthNodeEstimate>(),null,null,null);
        // Explicit aligned policy only; other opt-in laboratory profiles
        // and unaligned competing investment quotes remain blocked.
        if(provider.LocalNutritionAllocationBudget.HasValue && (!localSurplusGrowth || other.Length!=0))
            return new(SuefAiGrowthEvidence.UnsupportedProfile,Array.Empty<SuefAiBirthNodeEstimate>(),null,null,null);
        if(previous is null || !ReferenceEquals(previous.State,opening))
            return Missing(SuefAiGrowthEvidence.NoAcceptedClose);
        var account=opening.PurchasedDemography.Get(owner);
        var money=price.QuoteBatchWithinBudget(account,1UL,spendable/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
        if(money is null) return Missing(SuefAiGrowthEvidence.InsufficientCash);
        if(provider.LocalNutritionAllocationBudget is { } allocationBudget)
        {
            // Whole-world upper bound on native allocation work without
            // new movement or explicit work: each owner may buy at most
            // one worker in this collective AI batch. Using the owner's
            // entire census as one node overestimates eligible node work.
            // Human purchases/other orders defer this policy at the host.
            if(opening.EdgeTravels.Pending.Count!=0)
                return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
            var allWork=opening.Workers.Workers.GroupBy(w=>w.Owner).Aggregate(BigInteger.Zero,
                (sum,g)=>sum+SuefLocalNutritionAllocation.RequiredWork(
                    checked(g.Count()+1),20,checked(g.Count()+1)));
            if(allWork>allocationBudget)
                return Missing(SuefAiGrowthEvidence.NodeBudgetExceeded) with {
                    PopulationEvidence=SuefLocalPopulationEvidence.WorkBudgetExceeded};
            // Explicit bounded scenario work, not a population or money
            // cap. A missing estimate does not authorize a purchase.
            const long forecastBudget=5_000_000L;
            var reading=SuefLocalPopulationShadow.Read(session,demand,owner,forecastBudget);
            if(reading.Forecast is not {NutritionAware:true} forecast)
                return Missing(SuefAiGrowthEvidence.UnsupportedProfile) with {PopulationEvidence=reading.Evidence};
            var alignedQuote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
                owner.Value,1_000_000UL,money.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
                BigInteger.Zero,forecast.MinimumExpectedScaled);
            var alignedPreferred=FoundationEconomicOpportunityComparison.Choose(new[]{alignedQuote},horizonMicro,spendable);
            var alignedDraft=alignedPreferred is null?null:session.PrepareGrowthDraft(owner).WithQuantity(1UL);
            return new(SuefAiGrowthEvidence.CompleteConditional,Array.Empty<SuefAiBirthNodeEstimate>(),
                alignedQuote,alignedPreferred,alignedDraft,PopulationEvidence:reading.Evidence,PopulationForecast:forecast);
        }
        if(localSurplusGrowth && provider.InventoryDemand is not null)
        {
            // Do not compare incomparable gross-based alternatives to this
            // maintenance-aware return. First activation only, no second purchase.
            if(other.Length!=0 || account.PurchasedWorkers!=0UL)
                return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
            var reading=SuefLocalGrowthShadow.Read(session,demand,owner,forecastPurchase:true);
            if(reading.Forward is not { } forecast)
                return Missing(SuefAiGrowthEvidence.UnsupportedProfile) with {LocalEvidence=reading.Evidence};
            var localQuote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
                owner.Value,1_000_000UL,money.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,
                BigInteger.Zero,forecast.MinimumIncrementalScaled);
            var localPreferred=FoundationEconomicOpportunityComparison.Choose(new[]{localQuote},horizonMicro,spendable);
            var localDraft=localPreferred is null?null:session.PrepareGrowthDraft(owner).WithQuantity(1UL);
            return new(SuefAiGrowthEvidence.CompleteConditional,Array.Empty<SuefAiBirthNodeEstimate>(),
                localQuote,localPreferred,localDraft,reading.Evidence,forecast);
        }
        if(provider.InventoryDemand is not null || !provider.AutomaticIdleAllocation ||
            opening.EdgeTravels.Pending.Any(p=>p.Owner==owner))
            return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
        primary.Require(opening,demand);
        var intensity=new Dictionary<CommodityId,ulong>();
        foreach(var item in demand.Commodities)
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL) return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
            intensity.Add(item,values[0]);
        }
        var pool=SuefPurchasedGrowthAdmission.EligibleParents(opening,provider.Geography,owner);
        if(pool.Length==0) return Missing(SuefAiGrowthEvidence.NoEligibleParent);
        var groups=pool.GroupBy(p=>p.Node).OrderBy(g=>g.Key.FineStrategicCellId.Value).ToArray();
        if(groups.Length>maxBirthNodes) return Missing(SuefAiGrowthEvidence.NodeBudgetExceeded);
        var nodes=groups.Select(g=>g.Key).ToHashSet();
        var residents=opening.Workers.Workers.Where(w=>w.TacticalTileId.HasValue && nodes.Contains(w.TacticalTileId.Value))
            .ToLookup(w=>w.TacticalTileId!.Value);
        // Do not silently omit any possible birthplace or use foreign
        // production forecasts. Existing idle labor is an unresolved baseline.
        if(residents.Any(g=>g.Any(w=>w.Owner!=owner || w.Activity!=PhysicalWorkerActivity.Producing)))
            return Missing(SuefAiGrowthEvidence.UnsupportedProfile);
        var signals=SuefMarketSignals.From(previous.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines);
        // Birthplace candidates are already occupied by eligible own
        // parents. Mineral quotes below never inspect a remote destination.
        var options=primary.Crops.Values.Select(c=>(Role:PhysicalWorkerOccupation.Agriculture,Item:c))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)
            options=options.Concat(FoundationMineralCommodityCatalog.Commodities
                .Select(c=>(Role:PhysicalWorkerOccupation.Mining,Item:c)));
        var choices=options.OrderBy(c=>c.Role).ThenBy(c=>c.Item.Value).ToArray();
        var estimates=new List<SuefAiBirthNodeEstimate>();
        BigInteger weighted=BigInteger.Zero;
        foreach(var group in groups)
        {
            var node=group.Key;
            var supply=new Dictionary<CommodityId,ulong>();
            var localDemand=new Dictionary<CommodityId,ulong>();
            foreach(var worker in residents[node])
            {
                foreach(var item in intensity)
                {
                    ulong d=checked((ulong)((UInt128)worker.DemandMultiplierMicro*item.Value/1_000_000U));
                    localDemand[item.Key]=checked(localDemand.GetValueOrDefault(item.Key)+d);
                }
                var goods=FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,worker,
                    primary.QuoteWithCapital(opening,owner,node,worker.Occupation!.Value,worker.Commodity).WholeTurnOutput,1_000_000UL);
                supply[worker.Commodity]=checked(supply.GetValueOrDefault(worker.Commodity)+goods);
            }
            BigInteger Adjust(CommodityId item,BigInteger gross)=>
                signals.Adjust(owner,node,item,gross)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            // Newborn has exactly one full unit of demand multiplier.
            BigInteger demandGain=BigInteger.Zero;
            foreach(var item in intensity)
            {
                ulong q=supply.GetValueOrDefault(item.Key),d=localDemand.GetValueOrDefault(item.Key);
                var before=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(d,0UL,0UL,q);
                var after=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(checked(d+item.Value),0UL,0UL,q);
                demandGain+=Adjust(item.Key,after)-Adjust(item.Key,before);
            }
            // Conditional forecast: use currently known parent H, not the
            // future closing diet or a preview of the actual lottery.
            // Group equal efficiencies; retain uniform weight per worker.
            // Optimize occupation within each hypothetical outcome before
            // averaging monetary returns (the marginal law is nonlinear).
            var people=residents[node].ToDictionary(w=>w.Id);
            var cohorts=group.GroupBy(parent=>opening.HumanEfficiency is { AppliesToProduction:true } h
                ? h.ReadProductionEfficiency(people[parent.Worker],opening.Treasury.LastSettledEconomicCycleOrdinal)
                : new BigInteger(1_000_000UL)).ToArray();
            BigInteger nodeWeighted=BigInteger.Zero;
            PhysicalWorkerOccupation? role=null; CommodityId? commodity=null;
            bool first=true,common=true;
            foreach(var cohort in cohorts)
            {
                BigInteger best=BigInteger.Zero;
                PhysicalWorkerOccupation? selectedRole=null; CommodityId? selectedItem=null;
                foreach(var choice in choices)
                {
                    ulong added=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                        primary.QuoteWithCapital(opening,owner,node,choice.Role,choice.Item).WholeTurnOutput,
                        1_000_000UL,cohort.Key));
                    if(added==0UL) continue;
                    ulong q=supply.GetValueOrDefault(choice.Item);
                    ulong d=checked(localDemand.GetValueOrDefault(choice.Item)+intensity[choice.Item]);
                    var gain=Adjust(choice.Item,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(d,q,q,added));
                    if(gain>best) { best=gain; selectedRole=choice.Role; selectedItem=choice.Item; }
                }
                if(first) { role=selectedRole; commodity=selectedItem; first=false; }
                else if(role!=selectedRole || commodity!=selectedItem) common=false;
                nodeWeighted+=(demandGain+best)*cohort.Count();
            }
            var nodeMean=BigInteger.DivRem(nodeWeighted,group.Count(),out var nodeRemainder);
            if(nodeRemainder.Sign<0) nodeMean-=BigInteger.One;
            estimates.Add(new(node,group.Count(),common?role:null,common?commodity:null,nodeMean));
            weighted+=nodeWeighted;
        }
        // Uniform draw over workers, NOT uniform over nodes. Floor once
        // globally; per-node means are presentation only.
        var mean=BigInteger.DivRem(weighted,pool.Length,out var remainder);
        if(remainder.Sign<0) mean-=BigInteger.One;
        var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
            owner.Value,1_000_000UL,money.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro,BigInteger.Zero,mean);
        var preferred=FoundationEconomicOpportunityComparison.Choose(other.Append(quote),horizonMicro,spendable);
        var draft=preferred?.Quote==quote?session.PrepareGrowthDraft(owner).WithQuantity(1UL):null;
        return new(SuefAiGrowthEvidence.Complete,Array.AsReadOnly(estimates.ToArray()),quote,preferred,draft);
    }
}
