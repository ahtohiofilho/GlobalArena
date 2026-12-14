using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAdjacentTrajectoryWorker(PhysicalWorkerId Worker,ulong OriginPresenceMicro,
    ulong DestinationPresenceMicro,ulong ProductiveTimeMicro,BigInteger OpeningEfficiencyMicro,
    BigInteger ClosingEfficiencyMicro)
{
    internal CommodityId ProjectedItem { get; init; }
}
internal sealed record SuefAdjacentTrajectoryTurn(SuefAdjacentEstimateArm Market,
    IReadOnlyList<SuefAdjacentTrajectoryWorker> Workers,ulong RemainingTravelMicro)
{
    internal ulong ConstructionCompletedMicro { get; init; }
    internal ulong OpeningCapitalMicro { get; init; }
    internal ulong ClosingCapitalMicro { get; init; }
    internal bool Activated { get; init; }
    internal ulong DirectRateHalfMicro { get; init; }
    internal ulong ProductiveConstructionCompletedMicro { get; init; }
    internal ulong ProductiveOpeningCapitalMicro { get; init; }
    internal ulong ProductiveClosingCapitalMicro { get; init; }
    internal bool ProductiveActivated { get; init; }
    internal SuefAdjacentInstalledDemand? InstalledDemand { get; init; }
    internal long AllocationEvaluations { get; init; }
    internal long StayNutritionWork { get; init; }
}
internal sealed record SuefAdjacentTrajectoryArm(IReadOnlyList<SuefAdjacentTrajectoryTurn> Turns)
{
    internal BigInteger OperatingResultScaled=>Turns.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.Market.OperatingResultScaled);
    internal long SearchComparisons=>Turns.Sum(t=>(long)t.Market.SearchComparisons);
}

// Conditional trajectory: same two markets and direct freight rate throughout.
// Opening occupations and demand multipliers stay fixed; only physical
// travel and food-derived efficiency evolve. No global solves or state writes.
internal sealed record SuefAdjacentProjectionIdentity(WorldState Opening,SuefFounderStep Step,
    PhysicalWorkerId? Builder,FoundationProductiveTarget? Target);

internal sealed record SuefAdjacentColonizationTrajectory(SuefAdjacentEstimateEvidence Evidence,
    ulong CrossingDurationMicro,ulong DirectRateHalfMicro,long ComparisonBound,
    SuefAdjacentTrajectoryArm? Stay,SuefAdjacentTrajectoryArm? Expand)
{
    internal SuefAdjacentProjectionIdentity? Identity { get; init; }
    internal SuefAdjacentTrajectoryArm? Logistics { get; init; }
    internal SuefAdjacentTrajectoryArm? Productive { get; init; }
    internal SuefAdjacentTrajectoryArm? Combined { get; init; }
    internal long StayNutritionWorkBound { get; init; }
    internal long StayNutritionWork=>Stay?.Turns.Sum(t=>t.StayNutritionWork)??0L;
    internal bool SequentialMarket { get; init; }
    internal long SequentialLotBound { get; init; }
    internal long SequentialLots=>new[]{Stay,Expand,Logistics,Productive,Combined}.Where(a=>a is not null)
        .Sum(a=>a!.Turns.Sum(t=>t.Market.Commodities.Sum(c=>(long)c.SequentialLots)));
    internal bool AllocationShadow { get; init; }
    internal long AllocationEvaluationBound { get; init; }
    internal long AllocationEvaluations=>new[]{Stay,Expand,Logistics,Productive,Combined}
        .Where(a=>a is not null).Sum(a=>a!.Turns.Sum(t=>t.AllocationEvaluations));
    internal BigInteger? CombinedCashDeltaAgainstStayScaled=>Combined is null || Stay is null?null:
        Combined.OperatingResultScaled-Stay.OperatingResultScaled-InvestmentScaled-ProductiveInvestmentScaled;
    internal BigInteger? CombinedCashDeltaAgainstBareScaled=>Combined is null || Expand is null?null:
        Combined.OperatingResultScaled-Expand.OperatingResultScaled-InvestmentScaled-ProductiveInvestmentScaled;
    internal BigInteger? InteractionScaled=>CombinedCashDeltaAgainstBareScaled-LogisticsCashDeltaAgainstBareScaled-ProductiveCashDeltaAgainstBareScaled;
    internal long TotalSearchComparisons=>(Stay?.SearchComparisons??0L)+(Expand?.SearchComparisons??0L)+
        (Logistics?.SearchComparisons??0L)+(Productive?.SearchComparisons??0L)+(Combined?.SearchComparisons??0L);
    internal BigInteger ProductiveInvestmentScaled { get; init; }
    internal BigInteger? ProductiveCashDeltaAgainstStayScaled=>Productive is null || Stay is null?null:
        Productive.OperatingResultScaled-Stay.OperatingResultScaled-ProductiveInvestmentScaled;
    internal BigInteger? ProductiveCashDeltaAgainstBareScaled=>Productive is null || Expand is null?null:
        Productive.OperatingResultScaled-Expand.OperatingResultScaled-ProductiveInvestmentScaled;
    internal BigInteger InvestmentScaled { get; init; }
    internal BigInteger? LogisticsCashDeltaAgainstStayScaled=>Logistics is null || Stay is null?null:
        Logistics.OperatingResultScaled-Stay.OperatingResultScaled-InvestmentScaled;
    internal BigInteger? LogisticsCashDeltaAgainstBareScaled=>Logistics is null || Expand is null?null:
        Logistics.OperatingResultScaled-Expand.OperatingResultScaled-InvestmentScaled;
    internal BigInteger? IncrementalOperatingResultScaled=>Stay is null || Expand is null?null:
        Expand.OperatingResultScaled-Stay.OperatingResultScaled;
    internal static SuefAdjacentColonizationTrajectory Missing(SuefAdjacentEstimateEvidence why)=>
        new(why,0UL,0UL,0L,null,null);

    internal SuefAdjacentColonizationEstimate FirstClose()=>Stay is null || Expand is null?
        SuefAdjacentColonizationEstimate.Missing(Evidence):
        new(Evidence,CrossingDurationMicro,DirectRateHalfMicro,
            checked(2L*Stay.Turns[0].Market.Commodities.Count*SuefTwoNodeCommodityEstimator.MaxComparisonsPerCommodity),
            Stay.Turns[0].Market,Expand.Turns[0].Market);

    internal static SuefAdjacentColonizationTrajectory Project(WorldState opening,SuefPrimaryProduction primary,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> residents,SuefFounderStep step,
        IReadOnlyList<CommodityId> items,IReadOnlyDictionary<CommodityId,ulong> intensity,
        ulong duration,ulong rate,uint tax,long bound,int turns,SuefAdjacentLogisticsPlan? plan=null,SuefAdjacentProductivePlan? productivePlan=null,bool allocationShadow=false,long allocationBound=0L,long sequentialLotBound=0L,SuefAdjacentStayNutritionPlan? stayNutrition=null)
    {
        const ulong whole=1_000_000UL;
        var nutrition=opening.HumanEfficiency!;
        var foods=items.Where(i=>i.Value is >=3U and <=8U).ToArray();
        var initial=residents.ToDictionary(w=>w.Id,w=>nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal));
        var technical=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        ulong Technical(PhysicalWorkerRuntimeRecord w,CommodityId item,PhysicalTacticalTileId node)
        {
            var role=SuefLocalGrowthSurplus.Role(item);
            var key=(node,item);
            if(!technical.TryGetValue(key,out ulong value))
            {
                value=primary.QuoteWithCapital(opening,w.Owner,node,role,item).WholeTurnOutput;
                technical.Add(key,value);
            }
            return value;
        }
        ulong Output(PhysicalWorkerRuntimeRecord w,CommodityId item,PhysicalTacticalTileId node,ulong time,BigInteger h,SuefAdjacentProductivePlan? productive,ulong openingCapital)
        {
            if(time==0UL) return 0UL;
            var role=SuefLocalGrowthSurplus.Role(item);
            var value=Technical(w,item,node);
            value=productive?.Output(w.Owner,item,role,node,value,openingCapital)??value;
            return checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(value,time,h));
        }
        SuefAdjacentTrajectoryArm? Arm(bool move,SuefAdjacentLogisticsPlan? investment=null,SuefAdjacentProductivePlan? productive=null)
        {
            var result=new List<SuefAdjacentTrajectoryTurn>(turns);
            var h=initial.ToDictionary(p=>p.Key,p=>p.Value);
            var occupations=residents.ToDictionary(w=>w.Id,w=>w.Commodity);
            ulong remaining=move?duration:0UL;
            ulong completed=0UL,capital=0UL;
            bool activated=false;
            ulong pCompleted=0UL,pCapital=0UL;
            bool pActivated=false;
            SuefCapitalDegradationResponse.Carry? carry=null,pCarry=null;
            bool stayAffected=stayNutrition?.InitiallyAffected??false;
            for(int turn=0;turn<turns;turn++)
            {
                ulong travel=Math.Min(remaining,whole);
                remaining-=travel;
                ulong openingCapital=capital;
                ulong pOpeningCapital=pCapital;
                var installed=SuefAdjacentInstalledDemand.Project(investment,openingCapital,productive,pOpeningCapital);
                ulong work=investment is null?0UL:Math.Min(whole,investment.RequiredWorkMicro-completed);
                ulong pWork=productive is null?0UL:Math.Min(whole-travel,productive.RequiredWorkMicro-pCompleted);
                completed+=work;pCompleted+=pWork;
                // Ground freight sees commissioned stock in the closing market;
                // installed demand and degradation see opening stock only.
                if(investment is not null && !activated && completed==investment.RequiredWorkMicro)
                { activated=true;capital=investment.MoneyMicro; }
                if(productive is not null && !pActivated && pCompleted==productive.RequiredWorkMicro)
                { pActivated=true;pCapital=productive.MoneyMicro; }
                ulong currentRate=investment?.Rate(capital)??rate;
                var presence=residents.Select(w=>
                {
                    bool crosses=move && w.Id==step.Worker;
                    ulong atA=crosses?travel:whole;
                    return (Worker:w.Id,AtA:atA,AtB:whole-atA,
                        Effort:crosses?whole-travel-pWork:whole-(investment?.Builder==w.Id?work:0UL));
                }).ToDictionary(p=>p.Worker);
                long allocationEvaluations=0L,stayWork=0L;
                if(!move && stayNutrition is not null && stayAffected)
                {
                    var choices=items.Select(i=>new SuefLocalGrowthChoice(SuefLocalGrowthSurplus.Role(i),i,
                        Technical(residents[0],i,step.Origin))).ToArray();
                    var localRows=items.Select(i=>new SuefLocalGrowthCommodity(i,
                        residents.Aggregate(0UL,(sum,w)=>checked(sum+(ulong)((UInt128)w.DemandMultiplierMicro*intensity[i]/whole))),
                        0UL,intensity[i],0UL)).ToArray();
                    var people=residents.Select(w=>new SuefAllocationPreviewResident(w.Id,occupations[w.Id],h[w.Id])).ToArray();
                    int offset=(int)((opening.Revision+(ulong)turn)%(ulong)people.Length);
                    foreach(var selected in people.Skip(offset).Concat(people.Take(offset)).Select(p=>p.Worker).ToArray())
                    {
                        var reconciled=localRows.Select(row=>row with {ExistingSupplyMicro=people.Where(p=>p.Item==row.Item)
                            .Aggregate(0UL,(sum,p)=>checked(sum+(ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                                choices.Single(c=>c.Item==row.Item).TechnicalOutputMicro,whole,p.EfficiencyMicro)))}).ToArray();
                        var next=SuefAllocationObjectivePreview.Compare(reconciled,choices,people,selected,
                            nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator).NutritionAware.Item;
                        if(next is not { } item)throw new InvalidOperationException("Stationary active worker lost its occupation.");
                        occupations[selected]=item;
                        int index=Array.FindIndex(people,p=>p.Worker==selected);
                        people[index]=people[index] with {Item=item};
                    }
                    stayWork=checked((long)SuefLocalNutritionAllocation.RequiredWork(residents.Count,items.Count,residents.Count));
                }
                // The sensitivity keeps stay and the arrival close fixed.
                // Reassess once per fully stationary post-arrival close,
                // excluding workers assigned explicit construction.
                if(allocationShadow && move && turn>0 && travel==0UL)
                {
                    var choices=items.Where(i=>i.Value<=8U).OrderBy(SuefLocalGrowthSurplus.Role).ThenBy(i=>i.Value).ToArray();
                    var eligible=residents.Where(w=>presence[w.Id].Effort==whole).OrderBy(w=>w.Id.Value).ToArray();
                    var prior=result[^1];
                    if(eligible.Length>0)
                    {
                        int offset=(int)((opening.Revision+(ulong)turn)%(ulong)eligible.Length);
                        var rotated=eligible.Skip(offset).Concat(eligible.Take(offset)).ToArray();
                        foreach(bool destination in new[]{false,true})
                        {
                            var node=destination?step.Target:step.Origin;
                            var local=eligible.Where(w=>(w.Id==step.Worker)==destination).ToArray();
                            if(local.Length==0)continue;
                            var demand=choices.ToDictionary(item=>item,item=>
                                checked(local.Aggregate(0UL,(sum,w)=>checked(sum+(ulong)((UInt128)w.DemandMultiplierMicro*
                                    intensity[item]/whole)))+
                                    (destination?installed.GroundDestination.GetValueOrDefault(item)+installed.ProductiveDestination.GetValueOrDefault(item):
                                        installed.GroundOrigin.GetValueOrDefault(item))));
                            var supply=new Dictionary<CommodityId,ulong>();
                            ulong Full(PhysicalWorkerRuntimeRecord w,CommodityId item)=>
                                Output(w,item,node,whole,h[w.Id],productive,pOpeningCapital);
                            foreach(var w in local)
                                supply[occupations[w.Id]]=checked(supply.GetValueOrDefault(occupations[w.Id])+Full(w,occupations[w.Id]));
                            foreach(var w in rotated.Where(w=>(w.Id==step.Worker)==destination))
                            {
                                occupations[w.Id]=SuefAdjacentAllocationShadow.Choose(occupations[w.Id],choices,demand,supply,
                                    item=>Full(w,item),(item,marginal)=>SuefAdjacentAllocationShadow.Adjust(marginal,
                                        prior.Market.Commodities.Single(r=>r.Input.Item==item),destination,prior.DirectRateHalfMicro));
                                allocationEvaluations+=choices.Length;
                            }
                        }
                    }
                }
                var supplyA=new Dictionary<CommodityId,ulong>();
                var supplyB=new Dictionary<CommodityId,ulong>();
                foreach(var w in residents)
                {
                    bool crosses=move && w.Id==step.Worker;
                    var supply=crosses?supplyB:supplyA;
                    var node=crosses?step.Target:step.Origin;
                    var item=occupations[w.Id];
                    supply[item]=checked(supply.GetValueOrDefault(item)+
                        Output(w,item,node,presence[w.Id].Effort,h[w.Id],productive,pOpeningCapital));
                }
                var rows=new List<SuefTwoNodeCommodityEstimate>();
                foreach(var item in items)
                {
                    ulong a=0UL,b=0UL;
                    foreach(var w in residents)
                    {
                        ulong Need(ulong time)=>checked((ulong)((UInt128)w.DemandMultiplierMicro*
                            intensity[item]*time/((UInt128)whole*whole)));
                        a=checked(a+Need(presence[w.Id].AtA));b=checked(b+Need(presence[w.Id].AtB));
                    }
                    a=checked(a+installed.GroundOrigin.GetValueOrDefault(item));
                    b=checked(b+installed.GroundDestination.GetValueOrDefault(item)+installed.ProductiveDestination.GetValueOrDefault(item));
                    var input=new SuefTwoNodeCommodityInput(item,a,b,supplyA.GetValueOrDefault(item),supplyB.GetValueOrDefault(item));
                    var estimate=sequentialLotBound>0L?
                        SuefTwoNodeSequentialMarket.Evaluate(input,step.Owner,step.Origin,step.Target,currentRate,tax):
                        SuefTwoNodeCommodityEstimator.Evaluate(input,currentRate,tax);
                    if(estimate is null) return null;
                    rows.Add(estimate);
                }
                // Attribute actual modeled receipts, not production or
                // capped maintenance, to residents by native presence.
                // The colonist can receive food at both nodes on arrival.
                var intake=residents.ToDictionary(w=>w.Id,w=>foods.ToDictionary(i=>i,_=>0UL));
                var atOrigin=presence.Values.Where(p=>p.AtA>0UL).Select(p=>(p.Worker,p.AtA)).ToArray();
                var atDestination=presence.Values.Where(p=>p.AtB>0UL).Select(p=>(p.Worker,p.AtB)).ToArray();
                void Attribute(CommodityId item,ulong received,IReadOnlyList<(PhysicalWorkerId Worker,ulong Time)> people)
                {
                    if(received==0UL) return;
                    foreach(var share in FoundationSettledFoodIntake.Split(received,people))
                        intake[share.Worker][item]=checked(intake[share.Worker][item]+share.Quantity);
                }
                foreach(var row in rows.Where(r=>foods.Contains(r.Input.Item)))
                {
                    Attribute(row.Input.Item,row.OriginReceivedMicro,atOrigin);
                    Attribute(row.Input.Item,row.DestinationReceivedMicro,atDestination);
                }
                var workers=residents.Select(w=>
                {
                    var p=presence[w.Id];
                    var next=FoundationRootNutritionFixedPoint.Evaluate(whole,
                        foods.Select(item=>new FoundationRootNutritionInput(item,intake[w.Id][item],
                            nutrition.SubsistenceMicroPerWholeGood)),nutrition.BetaNumerator,nutrition.BetaDenominator);
                    return new SuefAdjacentTrajectoryWorker(w.Id,p.AtA,p.AtB,p.Effort,h[w.Id],next.EfficiencyMicro)
                    { ProjectedItem=occupations[w.Id] };
                }).ToArray();
                if(investment is not null &&
                    investment.Degrade(openingCapital,installed.GroundOrigin,rows,carry,installed.GroundDestination) is { } loss)
                { capital=loss.SurvivingCapitalMicro;carry=loss.Residual; }
                if(productive is not null &&
                    productive.Degrade(pOpeningCapital,installed.ProductiveDestination,rows,pCarry) is { } productiveLoss)
                { pCapital=productiveLoss.SurvivingCapitalMicro;pCarry=productiveLoss.Residual; }
                // Preserve the standalone productive arm's existing summary.
                // In combined arms the original fields refer to ground.
                var market=new SuefAdjacentEstimateArm(rows.AsReadOnly());
                if(!move && stayNutrition is not null)
                {
                    var prior=turn==0?stayNutrition.OpeningMarket:result[^1].Market;
                    stayAffected=SuefAdjacentStayNutritionPlan.Changed(prior,market,stayNutrition.Threshold);
                }
                result.Add(new(market,Array.AsReadOnly(workers),remaining)
                { ConstructionCompletedMicro=investment is null?pCompleted:completed,
                    OpeningCapitalMicro=investment is null?pOpeningCapital:openingCapital,
                    ClosingCapitalMicro=investment is null?pCapital:capital,
                    Activated=investment is null?pActivated:activated,DirectRateHalfMicro=currentRate,
                    ProductiveConstructionCompletedMicro=pCompleted,ProductiveOpeningCapitalMicro=pOpeningCapital,
                    ProductiveClosingCapitalMicro=pCapital,ProductiveActivated=pActivated,InstalledDemand=installed,AllocationEvaluations=allocationEvaluations,StayNutritionWork=stayWork });
                h=workers.ToDictionary(w=>w.Worker,w=>w.ClosingEfficiencyMicro);
            }
            return new(result.AsReadOnly());
        }
        var stay=Arm(false);var expand=Arm(true);
        if(stay is null || expand is null) return Missing(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation);
        var logistics=plan is null?null:Arm(true,plan);
        if(plan is not null && logistics is null) return Missing(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation);
        var productiveArm=productivePlan is null?null:Arm(true,productive:productivePlan);
        if(productivePlan is not null && productiveArm is null) return Missing(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation);
        var combined=plan is null || productivePlan is null?null:Arm(true,plan,productivePlan);
        if(plan is not null && productivePlan is not null && combined is null)
            return Missing(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation);
        var result=new SuefAdjacentColonizationTrajectory(SuefAdjacentEstimateEvidence.CompleteConditional,duration,rate,bound,stay,expand)
        { Identity=new(opening,step,plan?.Builder,productivePlan?.Target),
            Logistics=logistics,InvestmentScaled=plan?.InvestmentScaled??BigInteger.Zero,
            Productive=productiveArm,ProductiveInvestmentScaled=productivePlan?.InvestmentScaled??BigInteger.Zero,
            Combined=combined,AllocationShadow=allocationShadow,AllocationEvaluationBound=allocationBound,
            SequentialMarket=sequentialLotBound>0L,SequentialLotBound=sequentialLotBound,
            StayNutritionWorkBound=stayNutrition?.WorkBound??0L };
        if(result.StayNutritionWork>result.StayNutritionWorkBound)
            throw new InvalidOperationException("Stay nutrition projection exceeded its work bound.");
        if(result.SequentialLots>sequentialLotBound)
            throw new InvalidOperationException("Conditional market exceeded its sequential lot bound.");
        if(result.AllocationEvaluations>allocationBound)
            throw new InvalidOperationException("Conditional allocation exceeded its evaluation bound.");
        if(result.TotalSearchComparisons>bound)
            throw new InvalidOperationException("Conditional trajectory exceeded its comparison bound.");
        return result;
    }
}
