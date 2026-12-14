using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialObjectiveOption(CommodityId? Item,
    SuefLocalGrowthScenario First,SuefLocalGrowthScenario Second)
{
    internal BigInteger TwoCloseSurplus=>First.OperatingSurplusScaled+Second.OperatingSurplusScaled;
    internal int ZeroNextH=>First.Diets.Count(d=>d.EfficiencyMicro.IsZero);
    internal BigInteger TotalSecondH=>Second.Diets.Aggregate(BigInteger.Zero,(sum,d)=>sum+d.EfficiencyMicro);
}
internal sealed record SuefTerritorialObjectiveReading(IReadOnlyList<SuefTerritorialObjectiveOption> Options,
    SuefTerritorialObjectiveOption Gross,SuefTerritorialObjectiveOption CurrentSurplus,
    SuefTerritorialObjectiveOption TwoCloseSurplus,SuefTerritorialObjectiveOption NutritionAware,int QuoteCount);

// Conditional isolated-node diagnostic. Fixed assignments, surviving capital,
// installed demand and physical effort over two closes. Full local receipts;
// no freight, imported food, new capital, degradation or automatic orders.
internal static class SuefTerritorialObjectivePreview
{
    internal static SuefTerritorialObjectiveReading Compare(WorldState opening,SuefPrimaryProduction primary,
        FoundationTerritorialProjection projection,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null)
    {
        if(opening.HumanEfficiency is not {AppliesToProduction:true} nutrition)
            throw new InvalidOperationException("Territorial nutrition preview requires actual opening H policy.");
        var local=(installed??Array.Empty<FoundationPhysicalPresenceDemand>()).Where(r=>r.Node==node).ToArray();
        if(local.Any(r=>r.Commodity.Value is >=3U and <=8U))
            throw new ArgumentException("Food-consuming installed assets require separate intake attribution.");
        var ranked=SuefTerritorialLocalMarginal.Rank(opening,primary,projection,demand,owner,node,worker,maxQuotes,local);
        var people=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).OrderBy(w=>w.Id.Value).ToArray();
        var workers=people.Select(w=>w.Id).ToArray();
        var selected=people.Single(w=>w.Id==worker);
        var reference=ranked.Alternatives.First().Reading;
        var installedByItem=local.ToDictionary(r=>r.Commodity,r=>r.DemandMicro);
        var rows=reference.Items.Select(r=>new SuefLocalGrowthCommodity(r.Item,
            checked(r.DemandMicro-installedByItem.GetValueOrDefault(r.Item)),
            installedByItem.GetValueOrDefault(r.Item),0UL,0UL)).ToArray();

        SuefTerritorialObjectiveOption Evaluate(CommodityId? item,IReadOnlyList<SuefTerritorialMarginalWorker> production)
        {
            SuefLocalGrowthScenario Close(Func<SuefTerritorialMarginalWorker,ulong> output)
            {
                var supply=production.GroupBy(w=>w.Item).ToDictionary(g=>g.Key,
                    g=>g.Aggregate(0UL,(sum,w)=>checked(sum+output(w))));
                return SuefLocalGrowthSurplus.Read(rows.Select(r=>r with
                    {ExistingSupplyMicro=supply.GetValueOrDefault(r.Item)}).ToArray(),workers,false,null,0UL,
                    nutrition.SubsistenceMicroPerWholeGood,nutrition.BetaNumerator,nutrition.BetaDenominator);
            }
            var first=Close(w=>w.GoodsMicro);
            var nextH=first.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            // Same assignment/effort and fixed surviving capital imply the
            // same technical output, not the same nutrition-adjusted goods.
            var second=Close(w=>checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(
                w.TechnicalOutputMicro,1_000_000UL,nextH[w.Worker])));
            return new(item,first,second);
        }
        var options=new List<SuefTerritorialObjectiveOption>{
            Evaluate(selected.Activity==PhysicalWorkerActivity.Producing?selected.Commodity:null,reference.Before)};
        options.AddRange(ranked.Alternatives.Where(a=>a.IsAdmissible(worker))
            .Select(a=>Evaluate(a.Item,a.Reading.After)));
        // Stable ordering retains the incumbent on exact ties. Report four
        // distinct objectives without adopting a new live decision rule.
        return new(options.AsReadOnly(),options.OrderByDescending(o=>o.First.GrossScaled).First(),
            options.OrderByDescending(o=>o.First.OperatingSurplusScaled).First(),
            options.OrderByDescending(o=>o.TwoCloseSurplus).First(),
            options.OrderBy(o=>o.ZeroNextH).ThenByDescending(o=>o.TwoCloseSurplus)
                .ThenByDescending(o=>o.TotalSecondH).ThenByDescending(o=>o.First.GrossScaled).First(),
            ranked.QuoteCount);
    }
}
