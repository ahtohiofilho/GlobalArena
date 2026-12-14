using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefLocalGrowthResident(PhysicalWorkerId Worker,CommodityId Item,BigInteger EfficiencyMicro);
internal sealed record SuefLocalGrowthParentRange(PhysicalWorkerId Parent,BigInteger MinimumIncrementalScaled,
    BigInteger MaximumIncrementalScaled);
internal sealed record SuefLocalGrowthPopulationCase(IReadOnlyList<SuefLocalGrowthParentRange> Parents,
    BigInteger MinimumExpectedScaled,BigInteger MaximumExpectedScaled);
internal sealed record SuefLocalGrowthPopulationForecastResult(IReadOnlyList<SuefLocalGrowthPopulationCase> Cases,
    BigInteger MinimumExpectedScaled,BigInteger MaximumExpectedScaled,long WorkerEvaluationBudget,
    bool NutritionAware=false);

// Detached, one-owner one-node, equal full-turn presence. No live planner,
// market, lottery, state mutation or prediction of capital deterioration.
// Enumerate cyclic rotations (not arbitrary permutations) of the native
// sorted local worker order and the idle-only/no-reassessment alternatives.
// Historical default uses isolated gross. Explicit nutrition mode reuses
// the native local preview objective, conditional on scope/budget remaining
// eligible in both forecast closes. No historical external market signals.
internal static class SuefLocalGrowthPopulationForecast
{
    private sealed record Allocation(IReadOnlyDictionary<PhysicalWorkerId,CommodityId?> Items,
        SuefLocalGrowthScenario Scenario);

    // null means the caller's explicit work budget is insufficient; never
    // substitute a zero return, truncate the parent pool or cherry-pick cases.
    internal static SuefLocalGrowthPopulationForecastResult? TryForecast(
        IReadOnlyList<SuefLocalGrowthCommodity> commodities,IReadOnlyList<SuefLocalGrowthChoice> choices,
        IReadOnlyList<SuefLocalGrowthResident> residents,PhysicalWorkerId newborn,
        ulong conversion,ulong betaNumerator,ulong betaDenominator,long maxWorkerEvaluations,
        bool nutritionAware=false)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(residents);
        if(residents.Count==0 || !newborn.IsValid || maxWorkerEvaluations<=0 ||
            conversion==0UL || betaDenominator==0UL ||
            residents.Any(w=>!w.Worker.IsValid || w.Worker==newborn || w.EfficiencyMicro.Sign<0) ||
            residents.Select(w=>w.Worker).Distinct().Count()!=residents.Count)
            throw new ArgumentException("Require valid distinct resident and hypothetical newborn identities, H, nutrition and budget.");
        var rows=commodities.OrderBy(c=>c.Item.Value).ToArray();
        var options=choices.OrderBy(c=>c.Occupation).ThenBy(c=>c.Item.Value).ToArray();
        if(rows.Length is not (8 or 20) ||
            !rows.Select(r=>r.Item.Value).SequenceEqual(Enumerable.Range(1,rows.Length).Select(i=>(uint)i)) ||
            rows.Any(r=>r.ExistingWorkerDemandMicro==0UL || r.NewWorkerDemandMicro==0UL ||
                (r.Item.Value is >=3U and <=8U && r.InstalledDemandMicro!=0UL)) ||
            options.Length!=rows.Length || !options.Select(o=>o.Item).ToHashSet().SetEquals(rows.Select(r=>r.Item)) ||
            options.Any(o=>o.Occupation!=SuefLocalGrowthSurplus.Role(o.Item)) ||
            residents.Any(w=>!rows.Any(r=>r.Item==w.Item)))
            throw new ArgumentException("Require complete canonical primary choices, incumbent items and positive nonfood-asset-compatible demand.");
        var n=new BigInteger(residents.Count);
        // Upper bound in resident-choice passes, before generating any cases.
        // Current: n rotations; each current case: n baseline rotations;
        // each of n parents: n+1 rotations plus idle-only newborn allocation.
        // Includes frozen-arm supply setup and diet reading via conservative
        // per-scenario resident count. This is not a wall-clock estimate.
        var work=(n+1)*n+(n+1)*((n+1)*n+n*(n+2)*(n+1));
        // In nutrition mode each worker decision evaluates a two-close
        // preview of all occupations and all residents. Charge conservatively
        // before evaluating any scenario; same per-choice work unit as
        // the native node budget, with n+1 residents as the upper bound.
        if(nutritionAware) work*=SuefLocalNutritionAllocation.RequiredWork(
            residents.Count+1,rows.Length,1);
        if(work>maxWorkerEvaluations) return null;

        var ids=residents.Select(w=>w.Worker).OrderBy(w=>w.Value).ToArray();
        var original=residents.ToDictionary(w=>w.Worker,w=>(CommodityId?)w.Item);
        var initialH=residents.ToDictionary(w=>w.Worker,w=>w.EfficiencyMicro);
        var technical=options.ToDictionary(o=>o.Item,o=>o.TechnicalOutputMicro);
        ulong Output(PhysicalWorkerId id,CommodityId item,IReadOnlyDictionary<PhysicalWorkerId,BigInteger> h)=>
            checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(technical[item],1_000_000UL,h[id]));
        foreach(var row in rows)
        {
            ulong expected=residents.Where(w=>w.Item==row.Item)
                .Aggregate(0UL,(sum,w)=>checked(sum+Output(w.Worker,row.Item,initialH)));
            if(expected!=row.ExistingSupplyMicro)
                throw new ArgumentException("Opening supply must reconcile with the complete resident census.");
        }

        Allocation Allocate(IReadOnlyDictionary<PhysicalWorkerId,CommodityId?> starting,
            IReadOnlyDictionary<PhysicalWorkerId,BigInteger> h,bool birth,IEnumerable<PhysicalWorkerId> order)
        {
            var assigned=starting.ToDictionary(p=>p.Key,p=>p.Value);
            var workers=assigned.Keys.OrderBy(w=>w.Value).ToArray();
            var supply=rows.ToDictionary(r=>r.Item,_=>0UL);
            var need=rows.ToDictionary(r=>r.Item,r=>checked(r.ExistingWorkerDemandMicro+
                r.InstalledDemandMicro+(birth?r.NewWorkerDemandMicro:0UL)));
            // Cache per-person outputs for this scenario, retaining exact floors.
            var output=workers.ToDictionary(w=>w,w=>options.ToDictionary(o=>o.Item,o=>Output(w,o.Item,h)));
            foreach(var w in workers)
                if(assigned[w] is { } item) supply[item]=checked(supply[item]+output[w][item]);
            foreach(var w in order)
            {
                var incumbent=assigned[w];
                if(nutritionAware)
                {
                    // Same tested objective as the actual native allocator.
                    // Demand includes the newborn exactly once; no new H
                    // feedback between decisions in this opening.
                    var previewRows=rows.Select(r=>r with {
                        ExistingWorkerDemandMicro=checked(r.ExistingWorkerDemandMicro+
                            (birth?r.NewWorkerDemandMicro:0UL)),
                        ExistingSupplyMicro=supply[r.Item]}).ToArray();
                    var people=workers.Select(id=>new SuefAllocationPreviewResident(
                        id,assigned[id],h[id])).ToArray();
                    var next=SuefAllocationObjectivePreview.Compare(previewRows,options,people,w,
                        conversion,betaNumerator,betaDenominator).NutritionAware.Item;
                    if(incumbent is { } oldItem) supply[oldItem]=checked(supply[oldItem]-output[w][oldItem]);
                    assigned[w]=next;
                    if(next is { } newItem) supply[newItem]=checked(supply[newItem]+output[w][newItem]);
                    continue;
                }
                if(incumbent is { } old) supply[old]=checked(supply[old]-output[w][old]);
                BigInteger Score(CommodityId i)=>FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
                    need[i],supply[i],supply[i],output[w][i]);
                BigInteger best=incumbent is { } stay?Score(stay):BigInteger.Zero;
                var selected=incumbent;
                foreach(var option in options)
                {
                    if(option.Item==incumbent || output[w][option.Item]==0UL) continue;
                    var score=Score(option.Item);
                    if(score>best){best=score;selected=option.Item;}
                }
                assigned[w]=selected;
                if(selected is { } item) supply[item]=checked(supply[item]+output[w][item]);
            }
            var scenario= SuefLocalGrowthSurplus.Read(rows.Select(r=>r with
                {ExistingSupplyMicro=supply[r.Item]}).ToArray(),workers,birth,null,0UL,
                conversion,betaNumerator,betaDenominator);
            return new(assigned,scenario);
        }
        IEnumerable<PhysicalWorkerId[]> Orders(PhysicalWorkerId[] people,PhysicalWorkerId[] idleOnly)
        {
            yield return idleOnly;
            for(int offset=0;offset<people.Length;offset++)
                yield return people.Skip(offset).Concat(people.Take(offset)).ToArray();
        }

        var cases=new List<SuefLocalGrowthPopulationCase>();
        foreach(var currentOrder in Orders(ids,Array.Empty<PhysicalWorkerId>()))
        {
            var current=Allocate(original,initialH,false,currentOrder);
            var nextH=current.Scenario.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            var baselines=Orders(ids,Array.Empty<PhysicalWorkerId>()).Select(order=>
                Allocate(current.Items,nextH,false,order).Scenario.OperatingSurplusScaled).ToArray();
            var ranges=new List<SuefLocalGrowthParentRange>();
            foreach(var parent in ids)
            {
                var withBirth=current.Items.ToDictionary(p=>p.Key,p=>p.Value);
                withBirth.Add(newborn,null);
                var inherited=nextH.ToDictionary(p=>p.Key,p=>p.Value);
                inherited.Add(newborn,nextH[parent]);
                var birthIds=ids.Append(newborn).OrderBy(w=>w.Value).ToArray();
                var births=Orders(birthIds,new[]{newborn}).Select(order=>
                    Allocate(withBirth,inherited,true,order).Scenario.OperatingSurplusScaled).ToArray();
                ranges.Add(new(parent,births.Min()-baselines.Max(),births.Max()-baselines.Min()));
            }
            // All parents have equal probability. Average within each
            // common current case before taking the cross-case range.
            var low=SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(ranges.Select(r=>(1,r.MinimumIncrementalScaled)));
            var high=SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(ranges.Select(r=>(1,r.MaximumIncrementalScaled)));
            cases.Add(new(ranges.AsReadOnly(),low,high));
        }
        return new(cases.AsReadOnly(),cases.Min(c=>c.MinimumExpectedScaled),
            cases.Max(c=>c.MaximumExpectedScaled),(long)work,nutritionAware);
    }
}
