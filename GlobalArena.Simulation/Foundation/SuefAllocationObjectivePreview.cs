using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefAllocationPreviewResident(PhysicalWorkerId Worker,CommodityId? Item,BigInteger EfficiencyMicro);
internal sealed record SuefAllocationObjectiveOption(CommodityId? Item,SuefLocalGrowthScenario First,
    SuefLocalGrowthScenario Second)
{
    internal BigInteger TwoCloseSurplus=>First.OperatingSurplusScaled+Second.OperatingSurplusScaled;
    internal int ZeroNextH=>First.Diets.Count(d=>d.EfficiencyMicro.IsZero);
    internal BigInteger TotalSecondH=>Second.Diets.Aggregate(BigInteger.Zero,(sum,d)=>sum+d.EfficiencyMicro);
}
internal sealed record SuefAllocationObjectiveReading(IReadOnlyList<SuefAllocationObjectiveOption> Options,
    SuefAllocationObjectiveOption Gross,SuefAllocationObjectiveOption CurrentSurplus,
    SuefAllocationObjectiveOption TwoCloseSurplus,SuefAllocationObjectiveOption NutritionAware);

// Diagnostic comparison only: one owner/node, full local receipt, no
// freight/tolls, fixed technical quotes and maintenance basket, stationary
// presence, other occupations held fixed. No new global solve or live rule.
// Two closes project diet once, then retain the chosen occupations.
internal static class SuefAllocationObjectivePreview
{
    internal static SuefAllocationObjectiveReading Compare(
        IReadOnlyList<SuefLocalGrowthCommodity> commodities,IReadOnlyList<SuefLocalGrowthChoice> choices,
        IReadOnlyList<SuefAllocationPreviewResident> residents,PhysicalWorkerId selected,
        ulong conversion,ulong betaNumerator,ulong betaDenominator)
    {
        ArgumentNullException.ThrowIfNull(commodities);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(residents);
        if(residents.Count==0 || residents.Any(w=>!w.Worker.IsValid || w.EfficiencyMicro.Sign<0) ||
            residents.Select(w=>w.Worker).Distinct().Count()!=residents.Count ||
            !residents.Any(w=>w.Worker==selected) || conversion==0UL || betaDenominator==0UL)
            throw new ArgumentException("Require valid local residents, a selected worker and explicit nutrition.");
        var rows=commodities.OrderBy(r=>r.Item.Value).ToArray();
        var options=choices.OrderBy(c=>c.Occupation).ThenBy(c=>c.Item.Value).ToArray();
        if(rows.Length is not (8 or 20) ||
            !rows.Select(r=>r.Item.Value).SequenceEqual(Enumerable.Range(1,rows.Length).Select(i=>(uint)i)) ||
            rows.Any(r=>r.ExistingWorkerDemandMicro==0UL ||
                (r.Item.Value is >=3U and <=8U && r.InstalledDemandMicro!=0UL)) ||
            options.Length!=rows.Length || !options.Select(c=>c.Item).ToHashSet().SetEquals(rows.Select(r=>r.Item)) ||
            options.Any(c=>c.Occupation!=SuefLocalGrowthSurplus.Role(c.Item)) ||
            residents.Any(w=>w.Item is { } item && !rows.Any(r=>r.Item==item)))
            throw new ArgumentException("Require complete canonical choices and positive local worker demand.");
        var technical=options.ToDictionary(c=>c.Item,c=>c.TechnicalOutputMicro);
        var workers=residents.Select(w=>w.Worker).OrderBy(w=>w.Value).ToArray();
        var h=residents.ToDictionary(w=>w.Worker,w=>w.EfficiencyMicro);
        var incumbent=residents.Single(w=>w.Worker==selected).Item;
        var original=residents.ToDictionary(w=>w.Worker,w=>w.Item);
        ulong Output(PhysicalWorkerId worker,CommodityId item,IReadOnlyDictionary<PhysicalWorkerId,BigInteger> efficiency)
            =>checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(technical[item],1_000_000UL,efficiency[worker]));
        ulong Supply(CommodityId item,IReadOnlyDictionary<PhysicalWorkerId,CommodityId?> assigned,
            IReadOnlyDictionary<PhysicalWorkerId,BigInteger> efficiency)
            =>workers.Where(w=>assigned[w]==item).Aggregate(0UL,(sum,w)=>checked(sum+Output(w,item,efficiency)));
        if(rows.Any(r=>Supply(r.Item,original,h)!=r.ExistingSupplyMicro))
            throw new ArgumentException("Opening supply must reconcile with every local resident.");
        SuefLocalGrowthScenario Close(IReadOnlyDictionary<PhysicalWorkerId,CommodityId?> assigned,
            IReadOnlyDictionary<PhysicalWorkerId,BigInteger> efficiency)
            =>SuefLocalGrowthSurplus.Read(rows.Select(r=>r with {ExistingSupplyMicro=Supply(r.Item,assigned,efficiency)}).ToArray(),
                workers,false,null,0UL,conversion,betaNumerator,betaDenominator);
        // Retain incumbent first in exact ties; idle is a baseline only for
        // an actually idle worker, never an artificial active layoff.
        var candidates=new CommodityId?[]{incumbent}.Concat(options
            .Where(c=>c.Item!=incumbent && Output(selected,c.Item,h)>0UL)
            .Select(c=>(CommodityId?)c.Item));
        var results=candidates.Select(item=>
        {
            var assigned=original.ToDictionary(p=>p.Key,p=>p.Value);
            assigned[selected]=item;
            var first=Close(assigned,h);
            var nextH=first.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            var second=Close(assigned,nextH);
            return new SuefAllocationObjectiveOption(item,first,second);
        }).ToArray();
        // Stable ordering preserves incumbent on exact tie. Total local
        // gross and marginal gross have the same rank with other supply fixed.
        var gross=results.OrderByDescending(r=>r.First.GrossScaled).First();
        var current=results.OrderByDescending(r=>r.First.OperatingSurplusScaled).First();
        var twoClose=results.OrderByDescending(r=>r.TwoCloseSurplus).First();
        // Proposed candidate for discussion, NOT a rule: avoid predicted
        // zero efficiency where possible; then maximize two-close surplus,
        // then future H, then gross. No arbitrary money conversion of H.
        var nutrition=results.OrderBy(r=>r.ZeroNextH)
            .ThenByDescending(r=>r.TwoCloseSurplus)
            .ThenByDescending(r=>r.TotalSecondH)
            .ThenByDescending(r=>r.First.GrossScaled).First();
        return new(Array.AsReadOnly(results),gross,current,twoClose,nutrition);
    }
}
