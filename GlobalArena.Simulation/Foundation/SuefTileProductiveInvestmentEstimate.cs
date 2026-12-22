using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileInvestmentMaintenance(CommodityId Item,ulong AdditionalDemandMicro,ulong? ObservedPriceMicro)
{
    internal BigInteger? CostScaled=>ObservedPriceMicro is { } price?
        (BigInteger)AdditionalDemandMicro*price*FoundationPhysicalEconomicAccountingProposal.BasisPoints:null;
}

/// <summary>One authorized same-tile investment, one specified builder,
/// completed within one turn. Frozen opening workforce, capital and H.
/// No alternative market solve or projected canonical capital ledger.
/// </summary>
internal sealed class SuefTileProductiveInvestmentEstimate
{
    internal SuefProvincialInvestmentDraft Draft {get;}
    internal PhysicalWorkerId Builder {get;}
    internal ulong RequiredWorkMicro {get;}
    internal ulong SurvivingCapitalMicro {get;}
    internal ulong ReferenceCapitalMicro {get;}
    internal ulong BaselineOutputMicro {get;}
    internal ulong ConstructionOutputMicro {get;}
    internal ulong CommissionedOutputMicro {get;}
    internal BigInteger BaselineReceiptScaled {get;}
    internal BigInteger ConstructionReceiptScaled {get;}
    internal BigInteger CommissionedReceiptScaled {get;}
    internal IReadOnlyList<SuefTileInvestmentMaintenance> AdditionalMaintenance {get;}
    internal BigInteger? MaintenanceCostScaled {get;}
    internal FoundationEconomicOpportunityScore? Score {get;}
    internal bool IsCurrent=>Draft.IsCurrent;
    internal bool Improving=>IsCurrent&&Score is { } score&&score.IncrementalMoneyNumerator.Sign>0;

    private SuefTileProductiveInvestmentEstimate(SuefProvincialInvestmentDraft draft,PhysicalWorkerId builder,
        ulong work,ulong surviving,ulong reference,ulong baseline,ulong construction,ulong commissioned,
        BigInteger before,BigInteger during,BigInteger after,SuefTileInvestmentMaintenance[] maintenance,
        BigInteger? cost,FoundationEconomicOpportunityScore? score)
    {
        Draft=draft;Builder=builder;RequiredWorkMicro=work;SurvivingCapitalMicro=surviving;ReferenceCapitalMicro=reference;
        BaselineOutputMicro=baseline;ConstructionOutputMicro=construction;CommissionedOutputMicro=commissioned;
        BaselineReceiptScaled=before;ConstructionReceiptScaled=during;CommissionedReceiptScaled=after;
        AdditionalMaintenance=Array.AsReadOnly(maintenance);MaintenanceCostScaled=cost;Score=score;
    }

    internal static SuefTileProductiveInvestmentEstimate Prepare(SuefConsecutiveEconomicSession session,
        FoundationActivityCommodityDemandPolicy demand,SuefProvincialInvestmentPolicy policy,StrategicCellId province,
        SuefProductiveFundingOrder funding,PhysicalWorkerId builder,ulong horizonMicro)
    {
        ArgumentNullException.ThrowIfNull(policy);ArgumentNullException.ThrowIfNull(funding);
        if(horizonMicro==0UL||funding.MoneyMicro==0UL||!builder.IsValid)
            throw new ArgumentException("Require positive investment and horizon and valid builder.");
        var opening=session.Current;var prior=session.LatestAccepted;var provider=session.CurrentProvider;
        if(prior is null||!ReferenceEquals(prior.State,opening)||provider.PrimaryProduction is not { } primary||
            provider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate||
            provider.MilitaryUnits is not null||provider.Electrical is not null||provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            (provider.InventoryDemand is not null&&(!provider.SettleExperimentalMaintenance||prior.Maintenance is null)))
            throw new InvalidOperationException("Require accepted stationary primary investment opening.");
        primary.Require(opening,demand);
        const ulong whole=FoundationTileProductivityLaw.Whole;
        ulong work=FoundationConstructionWorkPolicy.RequiredWorkMicro(funding.MoneyMicro,rate);
        if(work>whole)throw new ArgumentException("Require one builder and at most one turn of construction.");
        var node=funding.Target.Node;
        var people=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).ToArray();
        if(people.Length==0||people.Any(w=>w.Owner!=policy.Owner||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))||
            !people.Any(w=>w.Id==builder&&w.CellId==province))
            throw new ArgumentException("Require own stationary workforce and authorized resident builder.");
        var selection=session.TileSpecialization!.Read(node);
        if(selection is null||!people.Any(w=>w.Activity==PhysicalWorkerActivity.Producing)||
            people.Any(w=>w.Activity==PhysicalWorkerActivity.Producing&&
                (w.Occupation!=selection.Occupation||w.Commodity!=selection.Item))||
            FoundationTerritorialProductionPolicy.Target(node,selection.Occupation,selection.Item)!=funding.Target)
            throw new ArgumentException("Invest only in the running specialization; conversion is a separate decision.");
        // Reuse actual native title, cash and project reservation validation
        // on a discarded fork. No spending or economic close occurs here.
        var draft=SuefProvincialInvestmentDraft.Prepare(session,policy,
            new[]{new SuefProvincialInvestmentProposal(province,Productive:funding)});
        var input=primary.TileProductivityInputs(opening,policy.Owner,node,selection.Occupation,selection.Item);
        ulong increased=checked(input.Surviving+funding.MoneyMicro);
        BigInteger H(PhysicalWorkerRuntimeRecord w)=>opening.HumanEfficiency is {AppliesToProduction:true} ledger?
            ledger.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal):whole;
        BigInteger n=(BigInteger)people.Length*whole;
        BigInteger effective=people.Aggregate(BigInteger.Zero,(sum,w)=>sum+whole*H(w));
        BigInteger lostWork=work*H(people.Single(w=>w.Id==builder));
        ulong Output(BigInteger effort,BigInteger human,ulong capital)=>checked((ulong)
            FoundationTileProductivityLaw.EffectiveOutputMicro(input.Natural,effort,capital,input.Reference,human));
        // The reduced N affects all remaining workers, not just the builder.
        ulong baseline=Output(n,effective,input.Surviving);
        ulong construction=Output(n-work,effective-lostWork,input.Surviving);
        ulong commissioned=Output(n,effective,increased);
        var installed=provider.InventoryDemand is { } inventory?
            SuefInstalledDemand.Project(opening,provider,inventory):null;
        var need=SuefTileOrdinaryAllocation.Need(demand,people,
            installed?.Demand.Where(r=>r.Node==node)??Array.Empty<FoundationPhysicalPresenceDemand>());
        var signals=SuefMarketSignals.From(prior.Witness.Demand,prior.Witness.Supply,prior.Witness.Lines);
        BigInteger Receipt(ulong quantity,ulong localNeed)=>signals.Adjust(policy.Owner,node,selection.Item,
            FoundationLocalBaseCalendarPlanner.LocalMarginalGross(localNeed,0UL,0UL,quantity))*
            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        var maintenance=new List<SuefTileInvestmentMaintenance>();
        if(provider.InventoryDemand is { } basket&&installed is not null)
        {
            var source=FoundationInventoryDemandProjector.Source(funding.Target);
            var old=basket.Integrate(source,input.Surviving).ToDictionary(r=>r.Commodity,r=>r.Numerator);
            var after=basket.Integrate(source,increased).ToDictionary(r=>r.Commodity,r=>r.Numerator);
            // Aggregate with existing assets before flooring: identical
            // rounding boundary to native installed-demand projection.
            var current=installed.Contributions.Where(r=>r.Owner==policy.Owner&&r.Node==node)
                .GroupBy(r=>r.Commodity).ToDictionary(g=>g.Key,g=>g.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.Numerator));
            var prices=prior.Witness.Lines.Where(l=>l.Buyer==policy.Owner&&l.BuyerTile==node)
                .GroupBy(l=>l.Commodity).ToDictionary(g=>g.Key,g=>g.Select(l=>l.MarketPriceMicroPerWholeGood).Distinct().Single());
            foreach(var item in old.Keys.Concat(after.Keys).Distinct().OrderBy(i=>i.Value))
            {
                var raw=current.GetValueOrDefault(item);
                var extra=2*(after.GetValueOrDefault(item)-old.GetValueOrDefault(item));
                ulong added=checked((ulong)((raw+extra)/installed.Denominator-raw/installed.Denominator));
                if(added==0UL)continue;
                maintenance.Add(new(item,added,prices.TryGetValue(item,out var price)?price:null));
            }
        }
        BigInteger? cost=maintenance.Any(r=>!r.CostScaled.HasValue)?null:
            maintenance.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.CostScaled!.Value);
        ulong ordinaryNeed=need[selection.Item];
        ulong futureNeed=checked(ordinaryNeed+maintenance.Where(r=>r.Item==selection.Item)
            .Aggregate(0UL,(sum,r)=>checked(sum+r.AdditionalDemandMicro)));
        var beforeReceipt=Receipt(baseline,ordinaryNeed);
        var duringReceipt=Receipt(construction,ordinaryNeed);
        var afterReceipt=Receipt(commissioned,futureNeed);
        var lost=beforeReceipt-duringReceipt;
        // A missing maintenance price is NOT free maintenance. Keep the
        // physical benefit visible but do not score incomplete economics.
        // The common opportunity comparator also requires nonnegative loss.
        FoundationEconomicOpportunityScore? score=cost.HasValue&&lost.Sign>=0?
            FoundationEconomicOpportunityComparison.Evaluate(new(
                FoundationEconomicOpportunityKind.ProductiveCapital,node.FineStrategicCellId.Value,
                whole,draft.FundingScaled,lost,afterReceipt-beforeReceipt-cost.Value),horizonMicro):null;
        draft.RequireMatches(session);
        return new(draft,builder,work,input.Surviving,input.Reference,baseline,construction,commissioned,
            beforeReceipt,duringReceipt,afterReceipt,maintenance.ToArray(),cost,score);
    }
}
