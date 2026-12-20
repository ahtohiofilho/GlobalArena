using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialNetworkClose(IReadOnlyList<SuefNetworkCommodityEstimate> Goods,
    IReadOnlyList<SuefLocalGrowthDiet> Diets,BigInteger OperatingResultScaled,long Lots,long BuyerChecks);
internal sealed record SuefTerritorialNetworkOption(CommodityId? Item,SuefTerritorialNetworkClose First,
    SuefTerritorialNetworkClose Second)
{
    internal BigInteger TwoCloseResultScaled=>First.OperatingResultScaled+Second.OperatingResultScaled;
}
internal sealed record SuefTerritorialNetworkReading(ulong SourceCycle,
    IReadOnlyList<SuefTerritorialNetworkOption> Options,int QuoteCount,long Lots,long BuyerChecks,long BuyerCheckBound);

// Detached entire one-owner stationary economy. Freeze opening path rates,
// demand and technical stock for two closes; nutrition feeds next production.
// No native close, route search or canonical changes per alternative.
internal static class SuefTerritorialNetworkPreview
{
    internal static SuefTerritorialNetworkReading Compare(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned=null)
        =>CompareCore(session,paths,owner,node,worker,maxQuotes,maxBuyerChecks,planned,null,null);

    // Trusted detached evidence for the two closes AFTER a projected purchase
    // close. No canonical census or efficiency records are manufactured.
    internal static SuefTerritorialNetworkReading CompareFuture(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks,
        IReadOnlyDictionary<PhysicalWorkerId,BigInteger> forecastH,PhysicalWorkerRuntimeRecord? hypothetical=null)
        =>CompareCore(session,paths,owner,node,worker,maxQuotes,maxBuyerChecks,null,forecastH,hypothetical);

    private static SuefTerritorialNetworkReading CompareCore(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,CivilizationId owner,PhysicalTacticalTileId node,
        PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned,
        IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? forecastH,PhysicalWorkerRuntimeRecord? hypothetical)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var rates=paths.Read(session,owner);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(prior is null || !ReferenceEquals(prior.State,opening) || prior.Maintenance is null ||
            opening.Civilizations.Civilizations.Count!=1 || !opening.Civilizations.Civilizations.Contains(owner) ||
            provider.PrimaryProduction is not { } primary || provider.TerritorialProduction is not { } projection ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated) ||
            opening.EdgeTravels.Pending.Count!=0 || !provider.SettleExperimentalMaintenance)
            throw new InvalidOperationException("Require accepted one-owner territorial economy without pending construction.");
        var people=opening.Workers.Workers.ToArray();
        // The accepted close may append purchased newborns after the
        // market and nutrition settlement. They belong to the NEXT
        // opening, not the preceding physical timeline.
        var times=prior.Witness.Timeline.ToLookup(s=>s.Worker);
        var newborns=people.Where(w=>!times.Contains(w.Id)).ToArray();
        var births=prior.Witness.GrowthReservations.SelectMany(r=>r.Parents
            .Select(p=>(Owner:r.Owner,Node:p.Node))).GroupBy(p=>p)
            .ToDictionary(g=>g.Key,g=>g.Count());
        if(people.Any(w=>w.Owner!=owner || !w.TacticalTileId.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            prior.Witness.Timeline.Any(s=>!people.Any(w=>w.Id==s.Worker &&
                w.TacticalTileId==s.Node && w.Activity==s.Activity)) ||
            people.Where(w=>times.Contains(w.Id)).Any(w=>times[w.Id]
                .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))!=1_000_000UL) ||
            newborns.Length!=births.Values.Sum() ||
            newborns.Any(w=>w.Activity!=PhysicalWorkerActivity.Other ||
                w.Occupation!=PhysicalWorkerOccupation.Unassigned || w.NatalNode!=w.TacticalTileId ||
                w.DemandMultiplierMicro!=1_000_000UL || w.BirthWaitTurns.HasValue || w.UniformCityDemography) ||
            newborns.GroupBy(w=>(Owner:w.Owner,Node:w.TacticalTileId!.Value))
                .Any(g=>births.GetValueOrDefault(g.Key)!=g.Count()) ||
            (newborns.Length!=0 && (provider.PurchasedGrowth is null || !opening.PurchasedDemography.IsInitialized)))
            throw new InvalidOperationException("Require stationary census plus verified post-close purchased newborns.");
        if(hypothetical is not null)
        {
            if(provider.PurchasedGrowth is null || hypothetical.Owner!=owner || hypothetical.Id!=worker ||
                hypothetical.TacticalTileId!=node || hypothetical.NatalNode!=node ||
                hypothetical.Activity!=PhysicalWorkerActivity.Other ||
                hypothetical.Occupation!=PhysicalWorkerOccupation.Unassigned ||
                hypothetical.DemandMultiplierMicro!=1_000_000UL || hypothetical.BirthWaitTurns.HasValue ||
                hypothetical.UniformCityDemography || people.Any(w=>w.Id==worker) ||
                !people.Any(w=>w.TacticalTileId==node) || forecastH is null)
                throw new ArgumentException("Require a detached hypothetical purchased resident in an existing market.");
            people=people.Append(hypothetical).ToArray();
        }
        if(forecastH is not null && (forecastH.Count!=people.Length ||
            people.Any(w=>!forecastH.TryGetValue(w.Id,out var h) || h.Sign<0)))
            throw new ArgumentException("Require a matched forecast efficiency census.");
        var residents=people.GroupBy(w=>w.TacticalTileId!.Value)
            .ToDictionary(g=>g.Key,g=>g.OrderBy(w=>w.Id.Value).ToArray());
        var nodes=paths.Nodes;
        if(!residents.TryGetValue(node,out var local) ||
            !local.Any(w=>w.Id==worker))
            throw new ArgumentException("Require own selected worker.");
        bool hasCapital=opening.Constructions.Projects.Count!=0 ||
            opening.ProductiveInfrastructure.Projects.Count!=0;
        if(hasCapital && provider.InventoryDemand is null)
            throw new InvalidOperationException("Require installed-capital maintenance policy.");
        var installed=provider.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(opening,provider,inventory).Demand
            : Array.Empty<FoundationPhysicalPresenceDemand>();
        if(installed.Any(r=>r.Owner!=owner || r.Commodity.Value is >=3U and <=8U))
            throw new InvalidOperationException("Foreign installed demand or separate food attribution required.");
        if(!residents.Keys.Concat(installed.Select(r=>r.Node)).ToHashSet().SetEquals(nodes))
            throw new InvalidOperationException("Require complete resident and installed-demand path matrix.");
        var demand=prior.Witness.Settlement.Demand;
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(items.Length!=20 || primary.Minerals is null ||
            items.Any(i=>prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)==0UL || prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            throw new InvalidOperationException("Require complete integer-cargo catalog.");
        if(planned is not null && (planned.Keys.Any(id=>!people.Any(w=>w.Id==id)) ||
            planned.Values.Any(i=>!items.Contains(i))))
            throw new ArgumentException("Invalid provisional occupation.");
        bool Produces(PhysicalWorkerRuntimeRecord w)=>w.Activity==PhysicalWorkerActivity.Producing ||
            planned?.ContainsKey(w.Id)==true;
        int localProducers=local.Count(Produces);
        int remoteProducers=people.Count(Produces)-localProducers;
        var selected=local.Single(w=>w.Id==worker);
        bool idle=!Produces(selected);
        CommodityId? incumbent=idle?null:planned is not null && planned.TryGetValue(worker,out var item)?item:selected.Commodity;
        int alternatives=items.Length-(idle?0:1);
        int quoteBound=checked(localProducers+alternatives*(localProducers+(idle?1:0))+remoteProducers);
        long bound=checked(2L*(alternatives+1)*items.Length*nodes.Count*nodes.Count);
        if(maxQuotes<quoteBound || maxBuyerChecks<bound)
            throw new InvalidOperationException("Network quote or buyer-check budget exceeded.");
        uint tax=prior.Witness.Settlement.TaxRates.Single(t=>t.Civilization==owner).GrossRevenueBasisPoints;
        var rank=SuefTerritorialLocalMarginal.Rank(opening,primary,projection,demand,owner,node,worker,
            maxQuotes-remoteProducers,installed:installed,planned:planned,hypothetical:hypothetical,forecastH:forecastH);
        var baseline=rank.Alternatives.First().Reading;
        var fixedMarkets=nodes.Where(n=>n!=node && residents.ContainsKey(n)).ToDictionary(n=>n,n=>
            SuefTerritorialLocalMarginal.Baseline(opening,primary,projection,demand,owner,n,
                residents[n][0].Id,Math.Max(1,residents[n].Count(Produces)),planned,installed,forecastH));
        var demands=fixedMarkets.ToDictionary(p=>p.Key,p=>p.Value.Items.ToDictionary(i=>i.Item,i=>i.DemandMicro));
        demands.Add(node,baseline.Items.ToDictionary(i=>i.Item,i=>i.DemandMicro));
        var production=fixedMarkets.ToDictionary(p=>p.Key,p=>p.Value.Before);
        foreach(var n in nodes.Where(n=>!residents.ContainsKey(n)))
        {
            var byItem=installed.Where(r=>r.Node==n).ToDictionary(r=>r.Commodity,r=>r.DemandMicro);
            demands.Add(n,items.ToDictionary(i=>i,i=>byItem.GetValueOrDefault(i)));
            production.Add(n,Array.Empty<SuefTerritorialMarginalWorker>());
        }
        long checks=0,lots=0;
        SuefTerritorialNetworkClose Close(IReadOnlyDictionary<PhysicalTacticalTileId,IReadOnlyList<SuefTerritorialMarginalWorker>> supply)
        {
            var goods=new List<SuefNetworkCommodityEstimate>();
            foreach(var commodity in items)
            {
                var inputs=nodes.Select(n=>new SuefNetworkCommodityNode(n,demands[n][commodity],
                    supply[n].Where(w=>w.Item==commodity).Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro)))).ToArray();
                var result=SuefNetworkSequentialMarket.Evaluate(commodity,owner,inputs,rates,tax,
                    maxBuyerChecks-checks,prior.Witness.CyclePolicy.Cargo.CargoMicro(commodity,1_000_000UL)/1_000_000UL)??throw new InvalidOperationException("Network lot not admissible.");
                checks=checked(checks+result.BuyerChecks);
                lots=checked(lots+result.Lots);
                goods.Add(result);
            }
            var diets=new List<SuefLocalGrowthDiet>();
            foreach(var n in nodes.Where(residents.ContainsKey))
            {
                var presence=residents[n].Select(w=>(w.Id,1_000_000UL)).ToArray();
                var shares=goods.Where(g=>g.Item.Value is >=3U and <=8U).ToDictionary(g=>g.Item,g=>
                    FoundationSettledFoodIntake.Split(g.Nodes.Single(r=>r.Input.Node==n).ReceivedMicro,presence)
                        .ToDictionary(s=>s.Worker,s=>s.Quantity));
                diets.AddRange(residents[n].Select(w=>new SuefLocalGrowthDiet(w.Id,FoundationRootNutritionFixedPoint.Evaluate(
                    1_000_000UL,shares.Select(s=>new FoundationRootNutritionInput(s.Key,s.Value[w.Id],
                        nutrition.SubsistenceMicroPerWholeGood)),nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)));
            }
            return new(goods.AsReadOnly(),diets.AsReadOnly(),goods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.OperatingResultScaled),
                goods.Sum(g=>(long)g.Lots),goods.Sum(g=>g.BuyerChecks));
        }
        SuefTerritorialNetworkOption Option(CommodityId? choice,IReadOnlyList<SuefTerritorialMarginalWorker> candidate)
        {
            production[node]=candidate;
            var first=Close(production);
            var h=first.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            var next=production.ToDictionary(p=>p.Key,p=>(IReadOnlyList<SuefTerritorialMarginalWorker>)p.Value.Select(w=>w with
                {GoodsMicro=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(w.TechnicalOutputMicro,
                    1_000_000UL,h[w.Worker]))}).ToArray());
            return new(choice,first,Close(next));
        }
        var options=new List<SuefTerritorialNetworkOption>{Option(incumbent,baseline.Before)};
        options.AddRange(rank.Alternatives.Where(a=>a.IsAdmissible(worker)).Select(a=>Option(a.Item,a.Reading.After)));
        int quotes=checked(rank.QuoteCount+fixedMarkets.Values.Sum(r=>r.QuoteCount));
        if(quotes>quoteBound || checks>bound || !ReferenceEquals(opening,session.Current) ||
            !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Network preview violated opening or work bounds.");
        return new(opening.Revision,options.AsReadOnly(),quotes,lots,checks,bound);
    }
}
