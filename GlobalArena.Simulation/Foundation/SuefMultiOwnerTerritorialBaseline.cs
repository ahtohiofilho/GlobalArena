using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefMultiOwnerTerritorialReading(ulong SourceCycle,
    FoundationPhysicalCommodityMarketInputs Inputs,IReadOnlyList<SuefMultiOwnerMarketEstimate> Goods,
    IReadOnlyDictionary<CivilizationId,BigInteger> OperatingResultsScaled,SuefNutritionReading Nutrition,
    int QuoteCount,long BuyerChecks,long BuyerCheckBound);

// One unchanged stationary close, not an occupation planner. Reuse the
// native temporal projector and canonical lot order; no full market close,
// state mutation, route search, or hidden player-facing information.
internal static class SuefMultiOwnerTerritorialBaseline
{
    internal static SuefMultiOwnerTerritorialReading Compare(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,int maxQuotes,long maxBuyerChecks)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(paths);
        var rates=paths.Read(session);
        var tolls=paths.ReadTolls(session);
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(prior is null || !ReferenceEquals(prior.State,opening) || prior.Maintenance is null ||
            provider.PrimaryProduction is not { } primary || provider.TerritorialProduction is not { } projection ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            nutrition.SourceCycle!=opening.Revision ||
            !provider.SettleExperimentalMaintenance || provider.AutomaticIdleAllocation ||
            provider.AutomaticMigration is not null || opening.EdgeTravels.Pending.Count!=0 ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new InvalidOperationException("Require accepted stationary territorial economy without pending work or automatic changes.");
        var people=opening.Workers.Workers.OrderBy(w=>w.Id.Value).ToArray();
        if(people.Length==0 || people.Any(w=>!w.TacticalTileId.HasValue || !w.Occupation.HasValue ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            !people.Select(w=>(w.Owner,w.TacticalTileId!.Value)).ToHashSet().SetEquals(paths.Origins))
            throw new InvalidOperationException("Require exact stationary resident origins.");
        var demand=prior.Witness.Settlement.Demand;
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(items.Length!=20 || primary.Minerals is null ||
            items.Any(i=>prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)!=1_000_000UL))
            throw new InvalidOperationException("Require complete unit-cargo catalog.");
        int quotes=people.Count(w=>w.Activity==PhysicalWorkerActivity.Producing);
        // Each productive worker yields at most one lot in one commodity.
        // Every lot can inspect at most the complete set of physical nodes.
        long bound=checked((long)quotes*paths.Nodes.Count);
        if(maxQuotes<0 || maxBuyerChecks<0L || quotes>maxQuotes || bound>maxBuyerChecks)
            throw new InvalidOperationException("Multi-owner baseline quote or buyer-check budget exceeded.");
        if(provider.InventoryDemand is null &&
            (opening.Constructions.Projects.Count!=0 || opening.ProductiveInfrastructure.Projects.Count!=0))
            throw new InvalidOperationException("Require installed-capital maintenance policy.");
        var installed=provider.InventoryDemand is { } inventory
            ? SuefInstalledDemand.Project(opening,provider,inventory).Demand
            : Array.Empty<FoundationPhysicalPresenceDemand>();
        // The current six-crop nutrition model assigns all food receipts
        // to real residents. Do not silently treat installed food demand
        // as human consumption if a future inventory profile adds it.
        var foods=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i)).ToArray();
        if(!foods.All(items.Contains) || installed.Any(d=>foods.Contains(d.Commodity)))
            throw new InvalidOperationException("Require resident-only six-crop nutrition demand.");
        var timeline=people.Select(w=>new FoundationPersistentWorkerSlice(w.Id,w.TacticalTileId!.Value,
            0U,1_000_000U,w.Activity,w.Occupation!.Value,null)).ToArray();
        var temporal=FoundationTemporalEconomicTurnProjector.ProjectPersistent(opening,timeline,demand,
            retainWorkerDemand:provider.InventoryDemand is not null,suefProduction:primary,territorial:projection);
        var inputs=FoundationTemporalNativeMarketInputs.FromTemporal(opening,temporal,demand,installed);
        if(!inputs.DemandByCivilization.Select(d=>d.Tile).ToHashSet().SetEquals(paths.Nodes))
            throw new InvalidOperationException("Market inputs do not match captured destinations.");
        var taxes=prior.Witness.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        var results=new List<SuefMultiOwnerMarketEstimate>();
        long checks=0;
        foreach(var item in items)
        {
            var rows=inputs.DemandByCivilization.Where(d=>d.Commodity==item)
                .Select(d=>new SuefOwnerMarketDemand(d.Owner,d.Tile,d.DemandMicro)).ToArray();
            var lots=inputs.SupplyLots.Where(l=>l.Commodity==item)
                .Select(l=>new SuefOwnerMarketLot(l.Owner,l.Tile,l.CapacityMicroPerTurn)).ToArray();
            if(rows.Length==0)
            {
                if(lots.Length!=0)throw new InvalidOperationException("Supply without demand.");
                continue;
            }
            var destinations=rows.Select(d=>d.Node).ToHashSet();
            var itemRates=rates.Where(p=>destinations.Contains(p.Key.Source)&&destinations.Contains(p.Key.Target))
                .ToDictionary(p=>p.Key,p=>p.Value);
            var itemTolls=tolls.Where(p=>itemRates.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
            var result=SuefMultiOwnerSequentialMarket.Evaluate(item,rows,lots,itemRates,taxes,maxBuyerChecks-checks,itemTolls)
                ??throw new InvalidOperationException("Multi-owner lot not admissible.");
            checks=checked(checks+result.BuyerChecks);
            results.Add(result);
        }
        var finances=taxes.Keys.OrderBy(o=>o.Value).ToDictionary(o=>o,o=>results.Aggregate(BigInteger.Zero,
            (sum,g)=>sum+g.Finances.Single(f=>f.Owner==o).OperatingResultScaled));
        // Native food attribution is scoped by actual buyer owner AND node.
        // Imported food contributes exactly like domestic food; seller
        // ownership never changes the receiving worker's diet. The result
        // belongs to the projected closing cycle, not the opening H.
        var intake=FoundationSettledFoodIntake.AttributeByPresence(people,
            timeline.Select(s=>(s.Worker,s.Node,(ulong)s.DurationMicro)),
            results.SelectMany(g=>g.Shipments.Select(s=>(s.Buyer,s.Target,g.Item,s.GoodsMicro))),foods,
            food=>inputs.SupplyLots.Where(l=>l.Commodity==food)
                .Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn)));
        var byWorker=intake.ToLookup(r=>r.Worker);
        var records=people.Select(w=>new FoundationWorkerEfficiencyRecord(w.Id,w.Owner,
            FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,byWorker[w.Id].Select(r=>
                new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,nutrition.SubsistenceMicroPerWholeGood)),
                nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)).ToArray();
        var nextNutrition=new SuefNutritionReading(checked(opening.Revision+1UL),
            Array.AsReadOnly(intake),Array.AsReadOnly(records));
        if(checks>bound || temporal.Production.Count!=quotes ||
            !ReferenceEquals(opening,session.Current) || !ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Multi-owner baseline violated opening or work bounds.");
        return new(opening.Revision,inputs,results.AsReadOnly(),
            new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,BigInteger>(finances),nextNutrition,quotes,checks,bound);
    }
}
