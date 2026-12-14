using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialFoodObservation(CommodityId Item,ulong ProducedMicro,
    ulong LocalSoldMicro,ulong ExternalReceivedMicro);
internal sealed record SuefTerritorialFoodReceipt(CommodityId Item,ulong ProducedMicro,
    ulong LocalReceivedMicro,ulong ExternalReceivedMicro,bool UnobservedLocalRetention)
{
    internal ulong ReceivedMicro=>checked(LocalReceivedMicro+ExternalReceivedMicro);
}
internal sealed record SuefTerritorialAccessCase(uint ExternalRetentionBasisPoints,
    IReadOnlyList<SuefTerritorialFoodReceipt> Food,IReadOnlyList<SuefLocalGrowthDiet> Diets,
    IReadOnlyList<SuefTerritorialMarginalWorker> NextProduction,
    IReadOnlyList<SuefTerritorialMarginalWorker> CurrentProduction);
internal sealed record SuefTerritorialAccessOption(CommodityId? Item,SuefTerritorialAccessCase Continuity,
    SuefTerritorialAccessCase Stress);
internal sealed record SuefTerritorialAccessReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialFoodObservation> Observations,
    IReadOnlyList<SuefTerritorialAccessOption> Options,int QuoteCount,
    IReadOnlyList<SuefTerritorialMarginalItem> DemandReference);

// Lagged receipt scenarios, not a route forecast, a market solver or a
// live allocation criterion. External means outside this owner/node market
// (including domestic intertile flows). No guaranteed future imports.
internal static class SuefTerritorialAccessPreview
{
    private const uint Basis=10_000U;
    internal static SuefTerritorialAccessReading Compare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,uint stressRetention)
    {
        ArgumentNullException.ThrowIfNull(session);
        if(stressRetention>Basis)throw new ArgumentOutOfRangeException(nameof(stressRetention));
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(prior is null || !ReferenceEquals(prior.State,opening) ||
            provider.TerritorialProduction is not { } projection || provider.PrimaryProduction is not { } primary ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision)
            throw new InvalidOperationException("Require exact accepted territorial opening and closing nutrition.");
        var local=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).OrderBy(w=>w.Id.Value).ToArray();
        var ids=local.Select(w=>w.Id).ToHashSet();
        var presence=prior.Witness.Timeline.Where(s=>s.Node==node || ids.Contains(s.Worker)).ToArray();
        if(local.Length==0 || local.Any(w=>w.Owner!=owner) ||
            presence.Any(s=>s.Node!=node || !ids.Contains(s.Worker) ||
                s.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            local.Any(w=>presence.Where(s=>s.Worker==w.Id).Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))!=1_000_000UL))
            throw new InvalidOperationException("Require unchanged full-turn local population.");
        var installed=provider.InventoryDemand is { } policy?
            SuefInstalledDemand.Project(opening,provider,policy).Demand:Array.Empty<FoundationPhysicalPresenceDemand>();
        if(installed.Any(r=>r.Node==node && r.Commodity.Value is >=3U and <=8U) ||
            prior.OpeningInstalledDemand?.Demand.Any(r=>r.Node==node && r.Commodity.Value is >=3U and <=8U)==true)
            throw new InvalidOperationException("Food-consuming installed assets require separate receipt attribution.");

        var connected=SuefConnectedEconomy.Read(session,owner)!;
        var observed=Enumerable.Range(3,6).Select(i=>
        {
            var item=new CommodityId((uint)i);
            var row=connected.Rows.SingleOrDefault(r=>r.Node==node && r.Item==item);
            if(row is null)throw new InvalidOperationException("Missing local food market observation.");
            if(row.ProducedMicro!=row.SameNodeSoldMicro+row.DomesticIntertileSoldMicro+row.ExportedMicro ||
                row.ReceivedMicro!=row.SameNodeReceivedMicro+row.DomesticIntertileReceivedMicro+row.ImportedMicro ||
                row.SameNodeSoldMicro!=row.SameNodeReceivedMicro)
                throw new InvalidOperationException("Food observation fails settled quantity reconciliation.");
            return new SuefTerritorialFoodObservation(item,checked((ulong)row.ProducedMicro),
                checked((ulong)row.SameNodeSoldMicro),
                checked((ulong)(row.DomesticIntertileReceivedMicro+row.ImportedMicro)));
        }).ToArray();
        var ranked=SuefTerritorialLocalMarginal.Rank(opening,primary,projection,prior.Witness.Settlement.Demand,
            owner,node,worker,maxQuotes,installed);
        var selected=local.Single(w=>w.Id==worker);
        var baseline=ranked.Alternatives.First().Reading.Before;
        SuefTerritorialAccessCase Evaluate(IReadOnlyList<SuefTerritorialMarginalWorker> production,uint retention)
        {
            var food=observed.Select(o=>
            {
                ulong q=production.Where(w=>w.Item==o.Item).Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro));
                // Preserve observed local share of own output, not absolute
                // local deliveries. New production has no observed share:
                // assume local retention in this scenario, label the gap.
                ulong own=o.ProducedMicro==0UL?q:checked((ulong)((UInt128)q*o.LocalSoldMicro/o.ProducedMicro));
                ulong inbound=checked((ulong)((UInt128)o.ExternalReceivedMicro*retention/Basis));
                return new SuefTerritorialFoodReceipt(o.Item,q,own,inbound,o.ProducedMicro==0UL && q>0UL);
            }).ToArray();
            var workers=local.Select(w=>(w.Id,1_000_000UL)).ToArray();
            var shares=food.ToDictionary(g=>g.Item,g=>FoundationSettledFoodIntake.Split(g.ReceivedMicro,workers)
                .ToDictionary(s=>s.Worker,s=>s.Quantity));
            var diets=local.Select(w=>new SuefLocalGrowthDiet(w.Id,FoundationRootNutritionFixedPoint.Evaluate(
                1_000_000UL,shares.Select(s=>new FoundationRootNutritionInput(s.Key,s.Value[w.Id],
                    nutrition.SubsistenceMicroPerWholeGood)),nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)).ToArray();
            var h=diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            var next=production.Select(p=>p with {GoodsMicro=checked((ulong)
                FoundationRootNutritionFixedPoint.ProjectGoods(p.TechnicalOutputMicro,1_000_000UL,h[p.Worker]))}).ToArray();
            return new(retention,Array.AsReadOnly(food),Array.AsReadOnly(diets),Array.AsReadOnly(next),production);
        }
        SuefTerritorialAccessOption Option(CommodityId? item,IReadOnlyList<SuefTerritorialMarginalWorker> production)=>
            new(item,Evaluate(production,Basis),Evaluate(production,stressRetention));
        var options=new List<SuefTerritorialAccessOption>{
            Option(selected.Activity==PhysicalWorkerActivity.Producing?selected.Commodity:null,baseline)};
        options.AddRange(ranked.Alternatives.Where(a=>a.IsAdmissible(worker)).Select(a=>Option(a.Item,a.Reading.After)));
        return new(opening.Revision,Array.AsReadOnly(observed),options.AsReadOnly(),ranked.QuoteCount,ranked.Alternatives.First().Reading.Items);
    }
}
