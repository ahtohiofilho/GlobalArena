using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileHorizonCase(SuefTileMultiOwnerCase First,SuefNutritionReading FirstNutrition,
    IReadOnlyList<FoundationTemporalPhysicalProduction> SecondProduction,
    IReadOnlyList<SuefMultiOwnerMarketEstimate> SecondGoods,SuefNutritionReading SecondNutrition)
{
    internal BigInteger Result(CivilizationId owner)=>First.Result(owner)+
        SecondGoods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.Finances.Single(f=>f.Owner==owner).OperatingResultScaled);
    internal bool IntroducesOwnZeroH(SuefTileHorizonCase baseline,CivilizationId owner)
    {
        bool NewZero(SuefNutritionReading before,SuefNutritionReading after)=>
            before.Records.Where(h=>h.Owner==owner&&h.EfficiencyMicro.Sign>0)
                .Any(h=>after.Records.Single(n=>n.Worker==h.Worker).EfficiencyMicro.IsZero);
        return NewZero(baseline.FirstNutrition,FirstNutrition)||NewZero(baseline.SecondNutrition,SecondNutrition);
    }
}

/// <summary>Two consecutive conditional closes with exact nutrition
/// feedback. Freeze opening routes, productive stock, demand and workforce.
/// No publication, invented capital loss, or same-turn nutrition feedback.</summary>
internal sealed class SuefTileNutritionHorizon
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    internal CivilizationId Owner {get;}
    internal SuefTileHorizonCase Baseline {get;}
    internal IReadOnlyList<SuefTileHorizonCase> Options {get;}
    internal IReadOnlyList<CommodityId> UnpricedOptions {get;}
    internal SuefTileHorizonCase? Improvement {get;}
    internal int QuoteCount {get;}
    internal long BuyerChecks {get;}
    internal long BuyerCheckBound {get;}
    internal bool IsCurrent=>ReferenceEquals(_opening,_session.Current);

    private SuefTileNutritionHorizon(SuefConsecutiveEconomicSession session,WorldState opening,
        CivilizationId owner,SuefTileHorizonCase baseline,SuefTileHorizonCase[] options,
        CommodityId[] unpriced,int quotes,long checks,long bound)
    {
        _session=session;_opening=opening;Owner=owner;Baseline=baseline;Options=Array.AsReadOnly(options);
        UnpricedOptions=Array.AsReadOnly(unpriced);QuoteCount=quotes;BuyerChecks=checks;BuyerCheckBound=bound;
        // Strict two-close improvement. Zero-H deterioration is reported
        // separately, not an additional penalty or arbitrary threshold.
        Improvement=options.Where(o=>o.First.Choice!.Orders.Count>0&&o.Result(owner)>baseline.Result(owner))
            .OrderByDescending(o=>o.Result(owner)).ThenBy(o=>o.First.Choice!.Item.Value).FirstOrDefault();
    }

    // Selection is bound to the original immutable forecast, not a
    // caller-supplied alternative or claimed financial result.
    internal IReadOnlyList<SuefLocalOccupationOrder> SelectOrders(BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        if(Improvement is not { } choice||choice.Result(Owner)-Baseline.Result(Owner)<=marginScaled)
            return Array.Empty<SuefLocalOccupationOrder>();
        return choice.First.Choice!.Orders;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale nutrition horizon.");
    }

    internal static SuefTileNutritionHorizon Prepare(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        var rates=paths.Read(session);var tolls=paths.ReadTolls(session);
        var opening=session.Current;var prior=session.LatestAccepted!;
        var provider=session.CurrentProvider;
        if(opening.HumanEfficiency is not {AppliesToProduction:true} nutrition)
            throw new InvalidOperationException("Require native prior-close nutrition.");
        var foods=Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i)).ToArray();
        if(!foods.All(demand.Commodities.Contains)||
            (provider.InventoryDemand is { } inventory&&
                SuefInstalledDemand.Project(opening,provider,inventory).Demand.Any(r=>foods.Contains(r.Commodity))))
            throw new InvalidOperationException("Require six crop markets with resident-only food demand.");
        // One complete second-close projection per possible option plus
        // incumbent, and one seller lot per resident origin across goods.
        // Reserve all of it before entering the first-close screen.
        int arms=checked(demand.Commodities.Count+1);
        int secondQuoteBound=checked(arms*paths.Origins.Count);
        long secondBuyerBound=checked((long)secondQuoteBound*paths.Nodes.Count);
        if(maxQuotes<=secondQuoteBound||maxBuyerChecks<secondBuyerBound)
            throw new InvalidOperationException("Nutrition horizon budget exceeded.");
        var first=session.PreviewTileMultiOwnerNetwork(paths,owner,node,worker,
            maxQuotes-secondQuoteBound,maxBuyerChecks-secondBuyerBound);
        var people=opening.Workers.Workers.ToArray();
        var primary=provider.PrimaryProduction!;
        var taxes=prior.Witness.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        var cargo=prior.Witness.CyclePolicy.Cargo;
        var presence=people.Select(w=>(w.Id,w.TacticalTileId!.Value,1_000_000UL)).ToArray();
        var markets=first.Baseline.Goods.Select(g=>
        {
            var rows=g.Receipts.Select(r=>r.Input).ToArray();
            var destinations=rows.Select(r=>r.Node).ToHashSet();
            var itemRates=rates.Where(p=>destinations.Contains(p.Key.Source)&&destinations.Contains(p.Key.Target))
                .ToDictionary(p=>p.Key,p=>p.Value);
            return new Market(g.Item,rows,destinations,itemRates,tolls.Where(p=>itemRates.ContainsKey(p.Key))
                .ToDictionary(p=>p.Key,p=>p.Value),cargo.CargoMicro(g.Item,1_000_000UL)/1_000_000UL);
        }).ToArray();
        int quotes=first.QuoteCount;
        long checks=first.BuyerChecks;
        long bound=checked(first.BuyerCheckBound+secondBuyerBound);
        SuefNutritionReading Diet(IReadOnlyList<SuefMultiOwnerMarketEstimate> goods,ulong cycle)
        {
            var intake=FoundationSettledFoodIntake.AttributeByPresence(people,presence,
                goods.SelectMany(g=>g.Shipments.Select(l=>(l.Buyer,l.Target,g.Item,l.GoodsMicro))),foods,
                item=>goods.Where(g=>g.Item==item).SelectMany(g=>g.Shipments)
                    .Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)));
            var byWorker=intake.ToLookup(r=>r.Worker);
            var records=people.Select(w=>new FoundationWorkerEfficiencyRecord(w.Id,w.Owner,
                FoundationRootNutritionFixedPoint.Evaluate(1_000_000UL,byWorker[w.Id].Select(r=>
                    new FoundationRootNutritionInput(r.Commodity,r.ConsumedMicro,nutrition.SubsistenceMicroPerWholeGood)),
                    nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)).ToArray();
            return new(cycle,Array.AsReadOnly(intake),Array.AsReadOnly(records));
        }
        // Cache only second-close baseline lots/results. Changes to diet
        // can affect remote supply, so compare exact lots for every good.
        var fixedMarkets=new Dictionary<CommodityId,(SuefOwnerMarketLot[] Lots,SuefMultiOwnerMarketEstimate Result)>();
        SuefTileHorizonCase? Evaluate(SuefTileMultiOwnerCase arm,bool baseline)
        {
            ulong cycle=checked(opening.Revision+1UL);
            var h=Diet(arm.Goods,cycle);
            var assignments=(arm.Choice?.Orders??Array.Empty<SuefLocalOccupationOrder>()).ToDictionary(o=>o.Worker);
            var assigned=people.Select(w=>assignments.TryGetValue(w.Id,out var o)?
                new PhysicalWorkerRuntimeRecord(w.Id,w.Owner,w.CellId,o.Commodity,w.OutputMicroPerTurn,
                    PhysicalWorkerActivity.Producing,w.DemandMultiplierMicro,w.TacticalTileId,o.Occupation,
                    w.NatalNode,w.NatalCity,w.BirthWaitTurns,w.UniformCityDemography):w).ToArray();
            var timeline=assigned.Select(w=>new FoundationPersistentWorkerSlice(w.Id,w.TacticalTileId!.Value,
                0U,1_000_000U,w.Activity,w.Occupation!.Value,null)).ToArray();
            quotes=checked(quotes+assigned.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
                .Select(w=>(w.Owner,w.TacticalTileId)).Distinct().Count());
            var production=SuefTileProductivityProjection.ProjectForecast(opening,primary,
                assigned.ToDictionary(w=>w.Id),timeline,h.Records.ToDictionary(r=>r.Worker,r=>r.EfficiencyMicro));
            var lots=production.Where(r=>r.ProducedMicro>0UL).GroupBy(r=>(r.Commodity,r.Owner,r.Node))
                .ToLookup(g=>g.Key.Commodity,g=>new SuefOwnerMarketLot(g.Key.Owner,g.Key.Node,
                    g.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro))));
            if(lots.Any(g=>!markets.Any(m=>m.Item==g.Key)))return null;
            var goods=new List<SuefMultiOwnerMarketEstimate>();
            foreach(var m in markets)
            {
                var ordered=lots[m.Item].OrderBy(l=>l.Source.FineStrategicCellId.Value).ThenBy(l=>l.Seller.Value).ToArray();
                if(ordered.Any(l=>!m.Destinations.Contains(l.Source)))return null;
                if(!baseline&&fixedMarkets.TryGetValue(m.Item,out var cached)&&cached.Lots.SequenceEqual(ordered))
                {
                    goods.Add(cached.Result);continue;
                }
                long work=checked((long)ordered.Length*m.Destinations.Count);
                var result=SuefMultiOwnerSequentialMarket.Evaluate(m.Item,m.Rows,ordered,m.Rates,taxes,
                    maxBuyerChecks-checks,m.Tolls,m.CargoMultiple);
                checks=checked(checks+work);
                if(result is null)return null;
                if(baseline)fixedMarkets.Add(m.Item,(ordered,result));
                goods.Add(result);
            }
            return new(arm,h,Array.AsReadOnly(production),goods.AsReadOnly(),Diet(goods,checked(cycle+1UL)));
        }
        var stay=Evaluate(first.Baseline,true)??throw new InvalidOperationException("Unpriced second-close baseline.");
        var options=new List<SuefTileHorizonCase>();
        var unpriced=first.UnpricedOptions.ToList();
        foreach(var arm in first.Options)
        {
            var result=Evaluate(arm,false);
            if(result is null)unpriced.Add(arm.Choice!.Item);else options.Add(result);
        }
        if(quotes>maxQuotes||checks>bound||checks>maxBuyerChecks||!ReferenceEquals(opening,session.Current))
            throw new InvalidOperationException("Nutrition horizon violated opening or work bounds.");
        return new(session,opening,owner,stay,options.ToArray(),unpriced.OrderBy(i=>i.Value).ToArray(),quotes,checks,bound);
    }

    private sealed record Market(CommodityId Item,SuefOwnerMarketDemand[] Rows,HashSet<PhysicalTacticalTileId> Destinations,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> Rates,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>> Tolls,
        ulong CargoMultiple);
}
