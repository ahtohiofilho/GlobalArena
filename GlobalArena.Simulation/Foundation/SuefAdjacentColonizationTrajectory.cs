using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAdjacentTrajectoryWorker(PhysicalWorkerId Worker,ulong OriginPresenceMicro,
    ulong DestinationPresenceMicro,ulong ProductiveTimeMicro,BigInteger OpeningEfficiencyMicro,
    BigInteger ClosingEfficiencyMicro);
internal sealed record SuefAdjacentTrajectoryTurn(SuefAdjacentEstimateArm Market,
    IReadOnlyList<SuefAdjacentTrajectoryWorker> Workers,ulong RemainingTravelMicro)
{
    internal ulong ConstructionCompletedMicro { get; init; }
    internal ulong OpeningCapitalMicro { get; init; }
    internal ulong ClosingCapitalMicro { get; init; }
    internal bool Activated { get; init; }
    internal ulong DirectRateHalfMicro { get; init; }
}
internal sealed record SuefAdjacentTrajectoryArm(IReadOnlyList<SuefAdjacentTrajectoryTurn> Turns)
{
    internal BigInteger OperatingResultScaled=>Turns.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.Market.OperatingResultScaled);
    internal long SearchComparisons=>Turns.Sum(t=>(long)t.Market.SearchComparisons);
}

// Conditional trajectory: same two markets and direct freight rate throughout.
// Opening occupations and demand multipliers stay fixed; only physical
// travel and food-derived efficiency evolve. No global solves or state writes.
internal sealed record SuefAdjacentColonizationTrajectory(SuefAdjacentEstimateEvidence Evidence,
    ulong CrossingDurationMicro,ulong DirectRateHalfMicro,long ComparisonBound,
    SuefAdjacentTrajectoryArm? Stay,SuefAdjacentTrajectoryArm? Expand)
{
    internal SuefAdjacentTrajectoryArm? Logistics { get; init; }
    internal SuefAdjacentTrajectoryArm? Productive { get; init; }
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
        ulong duration,ulong rate,uint tax,long bound,int turns,SuefAdjacentLogisticsPlan? plan=null,SuefAdjacentProductivePlan? productivePlan=null)
    {
        const ulong whole=1_000_000UL;
        var nutrition=opening.HumanEfficiency!;
        var foods=items.Where(i=>i.Value is >=3U and <=8U).ToArray();
        var initial=residents.ToDictionary(w=>w.Id,w=>nutrition.ReadProductionEfficiency(w,opening.Treasury.LastSettledEconomicCycleOrdinal));
        var technical=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        ulong Output(PhysicalWorkerRuntimeRecord w,PhysicalTacticalTileId node,ulong time,BigInteger h,SuefAdjacentProductivePlan? productive,ulong openingCapital)
        {
            if(time==0UL) return 0UL;
            var key=(node,w.Commodity);
            if(!technical.TryGetValue(key,out ulong value))
            {
                value=primary.QuoteWithCapital(opening,w.Owner,node,w.Occupation!.Value,w.Commodity).WholeTurnOutput;
                technical.Add(key,value);
            }
            value=productive?.Output(w,node,value,openingCapital)??value;
            return checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(value,time,h));
        }
        SuefAdjacentTrajectoryArm? Arm(bool move,SuefAdjacentLogisticsPlan? investment=null,SuefAdjacentProductivePlan? productive=null)
        {
            var result=new List<SuefAdjacentTrajectoryTurn>(turns);
            var h=initial.ToDictionary(p=>p.Key,p=>p.Value);
            ulong remaining=move?duration:0UL;
            ulong completed=0UL,capital=0UL;
            bool activated=false;
            SuefCapitalDegradationResponse.Carry? carry=null;
            for(int turn=0;turn<turns;turn++)
            {
                ulong travel=Math.Min(remaining,whole);
                remaining-=travel;
                ulong openingCapital=capital;
                var installed=investment?.EndpointDemand(openingCapital);
                var productiveDemand=productive?.Demand(openingCapital);
                ulong work=investment is not null?Math.Min(whole,investment.RequiredWorkMicro-completed):
                    productive is not null?Math.Min(whole-travel,productive.RequiredWorkMicro-completed):0UL;
                completed+=work;
                // Ground freight sees commissioned stock in the closing market;
                // installed demand and degradation see opening stock only.
                if(investment is not null && !activated && completed==investment.RequiredWorkMicro)
                { activated=true;capital=investment.MoneyMicro; }
                if(productive is not null && !activated && completed==productive.RequiredWorkMicro)
                { activated=true;capital=productive.MoneyMicro; }
                ulong currentRate=investment?.Rate(capital)??rate;
                var presence=residents.Select(w=>
                {
                    bool crosses=move && w.Id==step.Worker;
                    ulong atA=crosses?travel:whole;
                    return (Worker:w.Id,AtA:atA,AtB:whole-atA,
                        Effort:crosses?whole-travel-(productive is not null?work:0UL):whole-(investment?.Builder==w.Id?work:0UL));
                }).ToDictionary(p=>p.Worker);
                var supplyA=new Dictionary<CommodityId,ulong>();
                var supplyB=new Dictionary<CommodityId,ulong>();
                foreach(var w in residents)
                {
                    bool crosses=move && w.Id==step.Worker;
                    var supply=crosses?supplyB:supplyA;
                    var node=crosses?step.Target:step.Origin;
                    supply[w.Commodity]=checked(supply.GetValueOrDefault(w.Commodity)+
                        Output(w,node,presence[w.Id].Effort,h[w.Id],productive,openingCapital));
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
                    ulong assetNeed=installed?.GetValueOrDefault(item)??0UL;
                    a=checked(a+assetNeed);b=checked(b+assetNeed+(productiveDemand?.GetValueOrDefault(item)??0UL));
                    var estimate=SuefTwoNodeCommodityEstimator.Evaluate(new(item,a,b,
                        supplyA.GetValueOrDefault(item),supplyB.GetValueOrDefault(item)),currentRate,tax);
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
                    return new SuefAdjacentTrajectoryWorker(w.Id,p.AtA,p.AtB,p.Effort,h[w.Id],next.EfficiencyMicro);
                }).ToArray();
                if(investment is not null && installed is not null &&
                    investment.Degrade(openingCapital,installed,rows,carry) is { } loss)
                { capital=loss.SurvivingCapitalMicro;carry=loss.Residual; }
                if(productive is not null && productiveDemand is not null &&
                    productive.Degrade(openingCapital,productiveDemand,rows,carry) is { } productiveLoss)
                { capital=productiveLoss.SurvivingCapitalMicro;carry=productiveLoss.Residual; }
                result.Add(new(new(rows.AsReadOnly()),Array.AsReadOnly(workers),remaining)
                { ConstructionCompletedMicro=completed,OpeningCapitalMicro=openingCapital,
                    ClosingCapitalMicro=capital,Activated=activated,DirectRateHalfMicro=currentRate });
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
        if(stay.SearchComparisons+expand.SearchComparisons+(logistics?.SearchComparisons??0L)+(productiveArm?.SearchComparisons??0L)>bound)
            throw new InvalidOperationException("Conditional trajectory exceeded its comparison bound.");
        return new(SuefAdjacentEstimateEvidence.CompleteConditional,duration,rate,bound,stay,expand)
        { Logistics=logistics,InvestmentScaled=plan?.InvestmentScaled??BigInteger.Zero,
            Productive=productiveArm,ProductiveInvestmentScaled=productivePlan?.InvestmentScaled??BigInteger.Zero };
    }
}
