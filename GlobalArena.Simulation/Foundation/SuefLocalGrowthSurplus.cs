using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefLocalGrowthCommodity(CommodityId Item,ulong ExistingWorkerDemandMicro,
    ulong InstalledDemandMicro,ulong NewWorkerDemandMicro,ulong ExistingSupplyMicro);
internal sealed record SuefLocalGrowthChoice(PhysicalWorkerOccupation Occupation,CommodityId Item,ulong TechnicalOutputMicro);
internal sealed record SuefLocalGrowthGood(CommodityId Item,ulong DemandMicro,ulong ReceivedMicro,
    ulong? PriceMicro,BigInteger GrossScaled,FoundationRealizedMaintenanceReading Maintenance);
internal sealed record SuefLocalGrowthDiet(PhysicalWorkerId Worker,BigInteger EfficiencyMicro);
internal sealed record SuefLocalGrowthScenario(IReadOnlyList<SuefLocalGrowthGood> Goods,
    BigInteger GrossScaled,BigInteger MaintenanceScaled,BigInteger OperatingSurplusScaled,
    IReadOnlyList<SuefLocalGrowthDiet> Diets);
internal sealed record SuefLocalGrowthAllocation(CommodityId? FounderItem,CommodityId? NewbornItem,SuefLocalGrowthScenario Scenario);
internal sealed record SuefLocalGrowthReassessment(SuefLocalGrowthEstimate Frozen,
    SuefLocalGrowthAllocation BaselineReassessed,SuefLocalGrowthAllocation FounderFirst,
    SuefLocalGrowthAllocation NewbornFirst,BigInteger MinimumIncrementalScaled,BigInteger MaximumIncrementalScaled);
internal sealed record SuefLocalGrowthForward(BigInteger MinimumIncrementalScaled,BigInteger MaximumIncrementalScaled);
internal sealed record SuefLocalGrowthEstimate(SuefLocalGrowthScenario Baseline,SuefLocalGrowthScenario WithBirth,
    SuefLocalGrowthChoice? Choice,ulong AddedSupplyMicro,BigInteger IncrementalOperatingSurplusScaled);

// Conditional one-node, one-owner, full-presence forecast. All output
// received locally, no external freight/tolls, own revenue tax returned.
// Existing occupations and surviving capital held fixed in both arms;
// only hypothetical newborn allocation uses the current gross criterion.
// This is NOT a native close, a forecast of all reassessed incumbents,
// a purchase draft, a market-connected estimate or an economic policy.
internal static class SuefLocalGrowthSurplus
{
    internal static SuefLocalGrowthEstimate Evaluate(
        IReadOnlyList<SuefLocalGrowthCommodity> commodities,
        IReadOnlyList<SuefLocalGrowthChoice> choices,
        IReadOnlyList<PhysicalWorkerId> residents,PhysicalWorkerId hypotheticalNewborn,
        BigInteger inheritedEfficiencyMicro,ulong foodConversionMicro,
        ulong betaNumerator,ulong betaDenominator)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(residents);
        if(residents.Count==0 || residents.Any(w=>!w.IsValid) ||
            residents.Distinct().Count()!=residents.Count || !hypotheticalNewborn.IsValid ||
            residents.Contains(hypotheticalNewborn) || inheritedEfficiencyMicro.Sign<0 ||
            foodConversionMicro==0UL || betaDenominator==0UL)
            throw new ArgumentException("Require unique full-presence residents, hypothetical newborn and explicit nutrition.");
        var rows=commodities.OrderBy(c=>c.Item.Value).ToArray();
        if(rows.Length is not (8 or 20) ||
            !rows.Select(c=>c.Item.Value).SequenceEqual(Enumerable.Range(1,rows.Length).Select(i=>(uint)i)) ||
            rows.Any(c=>c.ExistingWorkerDemandMicro==0UL || c.NewWorkerDemandMicro==0UL ||
                (c.Item.Value is >=3U and <=8U && c.InstalledDemandMicro!=0UL)))
            throw new ArgumentException("Require complete positive occupation-independent worker demand and nonfood installed demand.");
        var byItem=rows.ToDictionary(c=>c.Item);
        if(choices.Count!=rows.Length || choices.Select(c=>c.Item).Distinct().Count()!=rows.Length ||
            choices.Any(c=>!byItem.ContainsKey(c.Item) || c.Occupation!=Role(c.Item)))
            throw new ArgumentException("Require every canonical primary commodity option, including zero technical outputs.");
        var baseline=Read(rows,residents,false,null,0UL,foodConversionMicro,betaNumerator,betaDenominator);
        BigInteger best=BigInteger.Zero;
        SuefLocalGrowthChoice? selected=null;
        ulong added=0UL;
        // Exactly the native local gross law in the isolated/no-signal case.
        // Strict improvement and role/item tie order match idle assignment.
        foreach(var choice in choices.OrderBy(c=>c.Occupation).ThenBy(c=>c.Item.Value))
        {
            var r=byItem[choice.Item];
            ulong goods=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                choice.TechnicalOutputMicro,1_000_000UL,inheritedEfficiencyMicro));
            ulong need=checked(r.ExistingWorkerDemandMicro+r.InstalledDemandMicro+r.NewWorkerDemandMicro);
            var score=FoundationLocalBaseCalendarPlanner.LocalMarginalGross(need,r.ExistingSupplyMicro,
                r.ExistingSupplyMicro,goods);
            if(score>best) {best=score;selected=choice;added=goods;}
        }
        var after=Read(rows,residents.Append(hypotheticalNewborn).ToArray(),true,selected?.Item,added,
            foodConversionMicro,betaNumerator,betaDenominator);
        return new(baseline,after,selected,added,after.OperatingSurplusScaled-baseline.OperatingSurplusScaled);
    }

    // One-founder sensitivity: the growth event reopens incumbent allocation.
    // Native rotation across the full candidate set can put either worker
    // first at this node. Compare both local orders, and both incumbent
    // baseline cases. This is a conditional range, not a bound on future
    // H, external markets, capital changes or subsequent turns.
    internal static SuefLocalGrowthReassessment EvaluateSingleFounderReassessment(
        IReadOnlyList<SuefLocalGrowthCommodity> commodities,
        IReadOnlyList<SuefLocalGrowthChoice> choices,PhysicalWorkerId founder,
        PhysicalWorkerId newborn,CommodityId incumbent,BigInteger efficiency,
        ulong conversion,ulong betaNumerator,ulong betaDenominator)
    {
        var frozen=Evaluate(commodities,choices,new[]{founder},newborn,efficiency,
            conversion,betaNumerator,betaDenominator);
        var options=choices.OrderBy(c=>c.Occupation).ThenBy(c=>c.Item.Value).ToArray();
        var outputs=options.ToDictionary(c=>c.Item,c=>checked((ulong)
            FoundationRootNutritionFixedPoint.ProjectGoods(c.TechnicalOutputMicro,1_000_000UL,efficiency)));
        if(!outputs.TryGetValue(incumbent,out var incumbentOutput) ||
            commodities.Any(c=>c.ExistingSupplyMicro!=(c.Item==incumbent?incumbentOutput:0UL)))
            throw new ArgumentException("One incumbent's supply must match its technical quote and prior H.");
        SuefLocalGrowthAllocation Allocate(bool birth,bool newbornFirst)
        {
            var supply=commodities.ToDictionary(c=>c.Item,c=>c.ExistingSupplyMicro);
            var demand=commodities.ToDictionary(c=>c.Item,c=>checked(c.ExistingWorkerDemandMicro+
                c.InstalledDemandMicro+(birth?c.NewWorkerDemandMicro:0UL)));
            CommodityId? Select(CommodityId? current)
            {
                if(current is { } old) supply[old]=checked(supply[old]-outputs[old]);
                BigInteger Score(CommodityId i)=>FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
                    demand[i],supply[i],supply[i],outputs[i]);
                BigInteger best=current is { } stay?Score(stay):BigInteger.Zero;
                var chosen=current;
                foreach(var option in options)
                {
                    if(option.Item==current || outputs[option.Item]==0UL) continue;
                    var value=Score(option.Item);
                    if(value>best) {best=value;chosen=option.Item;}
                }
                if(chosen is { } selected) supply[selected]=checked(supply[selected]+outputs[selected]);
                return chosen;
            }
            CommodityId? parentChoice=incumbent,childChoice=null;
            if(birth && newbornFirst) childChoice=Select(null);
            parentChoice=Select(incumbent);
            if(birth && !newbornFirst) childChoice=Select(null);
            var scenario=Read(commodities.Select(c=>c with {ExistingSupplyMicro=supply[c.Item]}).ToArray(),
                birth?new[]{founder,newborn}:new[]{founder},birth,null,0UL,
                conversion,betaNumerator,betaDenominator);
            return new(parentChoice,childChoice,scenario);
        }
        var baseline=Allocate(false,false);
        var parentFirst=Allocate(true,false);
        var childFirst=Allocate(true,true);
        var min=BigInteger.Min(parentFirst.Scenario.OperatingSurplusScaled,childFirst.Scenario.OperatingSurplusScaled)-
            BigInteger.Max(frozen.Baseline.OperatingSurplusScaled,baseline.Scenario.OperatingSurplusScaled);
        var max=BigInteger.Max(parentFirst.Scenario.OperatingSurplusScaled,childFirst.Scenario.OperatingSurplusScaled)-
            BigInteger.Min(frozen.Baseline.OperatingSurplusScaled,baseline.Scenario.OperatingSurplusScaled);
        return new(frozen,baseline,parentFirst,childFirst,min,max);
    }

    // Purchase takes place after the current close. Project both possible
    // current incumbent cases, use the projected closing diet as next H
    // (also inherited by the newborn), then compare both next local orders.
    // This remains a local conditional forecast, not an eight-turn solve.
    internal static SuefLocalGrowthForward ForecastSingleFounder(
        IReadOnlyList<SuefLocalGrowthCommodity> commodities,IReadOnlyList<SuefLocalGrowthChoice> choices,
        PhysicalWorkerId founder,PhysicalWorkerId newborn,CommodityId incumbent,BigInteger efficiency,
        ulong conversion,ulong betaNumerator,ulong betaDenominator)
    {
        var current=EvaluateSingleFounderReassessment(commodities,choices,founder,newborn,incumbent,
            efficiency,conversion,betaNumerator,betaDenominator);
        var cases=new[]{
            (Item:incumbent,H:current.Frozen.Baseline.Diets.Single().EfficiencyMicro),
            (Item:current.BaselineReassessed.FounderItem!.Value,H:current.BaselineReassessed.Scenario.Diets.Single().EfficiencyMicro)
        }.Distinct();
        var next=cases.Select(c=>
        {
            ulong output=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                choices.Single(o=>o.Item==c.Item).TechnicalOutputMicro,1_000_000UL,c.H));
            var rows=commodities.Select(r=>r with {ExistingSupplyMicro=r.Item==c.Item?output:0UL}).ToArray();
            return EvaluateSingleFounderReassessment(rows,choices,founder,newborn,c.Item,c.H,
                conversion,betaNumerator,betaDenominator);
        }).ToArray();
        return new(next.Min(r=>r.MinimumIncrementalScaled),next.Max(r=>r.MaximumIncrementalScaled));
    }

    internal static PhysicalWorkerOccupation Role(CommodityId item)=>item.Value switch
    {
        1U=>PhysicalWorkerOccupation.Forestry,
        2U=>PhysicalWorkerOccupation.Mining,
        >=3U and <=8U=>PhysicalWorkerOccupation.Agriculture,
        _=>PhysicalWorkerOccupation.Mining
    };

    internal static SuefLocalGrowthScenario Read(IReadOnlyList<SuefLocalGrowthCommodity> rows,
        IReadOnlyList<PhysicalWorkerId> workers,bool withBirth,CommodityId? item,ulong added,
        ulong conversion,ulong betaNumerator,ulong betaDenominator)
    {
        var goods=new List<SuefLocalGrowthGood>();
        BigInteger gross=BigInteger.Zero,burden=BigInteger.Zero;
        foreach(var r in rows)
        {
            ulong d=checked(r.ExistingWorkerDemandMicro+r.InstalledDemandMicro+
                (withBirth?r.NewWorkerDemandMicro:0UL));
            ulong q=checked(r.ExistingSupplyMicro+(item==r.Item?added:0UL));
            ulong? price=q==0UL?null:checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)d*1_000_000UL*1_000_000UL/q));
            var value=(BigInteger)q*(price??0UL)*FoundationPhysicalEconomicAccountingProposal.BasisPoints;
            var maintenance=FoundationRealizedMaintenance.Evaluate(d,q,price);
            goods.Add(new(r.Item,d,q,price,value,maintenance));
            gross+=value;burden+=maintenance.BurdenScaled;
        }
        // Exact local equal full-turn presence shares, including receipts
        // above maintenance demand. No price of H or same-turn feedback.
        var presence=workers.Select(w=>(w,1_000_000UL)).ToArray();
        var shares=goods.Where(g=>g.Item.Value is >=3U and <=8U).ToDictionary(g=>g.Item,g=>
            FoundationSettledFoodIntake.Split(g.ReceivedMicro,presence).ToDictionary(s=>s.Worker,s=>s.Quantity));
        var diets=workers.OrderBy(w=>w.Value).Select(w=>new SuefLocalGrowthDiet(w,
            FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,
                shares.Select(s=>new FoundationRootNutritionInput(s.Key,s.Value[w],conversion)),
                betaNumerator,betaDenominator).EfficiencyMicro)).ToArray();
        return new(goods.AsReadOnly(),gross,burden,gross-burden,Array.AsReadOnly(diets));
    }

    // Average over hypothetical parent cohorts, not over nodes. The caller
    // must supply every eligible parent exactly once across all cohorts.
    // Round once, after aggregation; negative values floor toward -infinity.
    internal static BigInteger ExpectedIncrementalSurplus(
        IEnumerable<(int ParentCount,BigInteger IncrementalScaled)> cohorts)
    {
        ArgumentNullException.ThrowIfNull(cohorts);
        BigInteger sum=BigInteger.Zero,count=BigInteger.Zero;
        foreach(var c in cohorts)
        {
            if(c.ParentCount<=0) throw new ArgumentException("Every cohort must contain eligible parents.");
            sum+=c.ParentCount*c.IncrementalScaled;count+=c.ParentCount;
        }
        if(count.IsZero) throw new ArgumentException("No eligible parent cohort.");
        var mean=BigInteger.DivRem(sum,count,out var remainder);
        return remainder.Sign<0?mean-BigInteger.One:mean;
    }
}
