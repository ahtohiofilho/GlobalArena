using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialBilateralClose(IReadOnlyList<SuefTwoNodeCommodityEstimate> Goods,
    IReadOnlyList<SuefLocalGrowthDiet> Diets,BigInteger OperatingResultScaled,int Lots);
internal sealed record SuefTerritorialBilateralOption(CommodityId? Item,SuefTerritorialBilateralClose First,
    SuefTerritorialBilateralClose Second)
{
    internal BigInteger TwoCloseResultScaled=>First.OperatingResultScaled+Second.OperatingResultScaled;
}
internal sealed record SuefTerritorialBilateralReading(ulong SourceCycle,ulong DirectRateHalfMicro,
    IReadOnlyList<SuefTerritorialBilateralOption> Options,int QuoteCount,long LotBound,long Lots);

// Narrow laboratory scope: entire one-owner economy consists of two
// adjacent stationary markets, no capital. Idle residents remain consumers. Reuse native sequential
// allocation at a frozen direct ground rate; no global route search.
internal static class SuefTerritorialBilateralPreview
{
    internal static SuefTerritorialBilateralReading Compare(SuefConsecutiveEconomicSession session,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxLots,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned=null)
    {
        var opening=session.Current;
        var prior=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(prior is null || !ReferenceEquals(prior.State,opening) ||
            opening.Civilizations.Civilizations.Count!=1 || !opening.Civilizations.Civilizations.Contains(owner) ||
            provider.PrimaryProduction is not { } primary || provider.TerritorialProduction is not { } projection ||
            opening.HumanEfficiency is not {AppliesToProduction:true} nutrition ||
            opening.Constructions.Projects.Count!=0 || opening.ProductiveInfrastructure.Projects.Count!=0 ||
            opening.EdgeTravels.Pending.Count!=0 || !provider.SettleExperimentalMaintenance)
            throw new InvalidOperationException("Require accepted capital-free one-owner territorial economy.");
        var people=opening.Workers.Workers.ToArray();
        if(people.Any(w=>w.Owner!=owner || !w.TacticalTileId.HasValue || w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require stationary producers or idle residents.");
        if(planned is not null && planned.Keys.Any(id=>!people.Any(w=>w.Id==id)))
            throw new ArgumentException("Planned occupation must belong to the stationary census.");
        var nodes=people.Select(w=>w.TacticalTileId!.Value).Distinct().ToArray();
        if(nodes.Length!=2 || !nodes.Contains(node))throw new InvalidOperationException("Require exactly two markets.");
        var other=nodes.Single(n=>n!=node);
        var local=people.Where(w=>w.TacticalTileId==node).OrderBy(w=>w.Id.Value).ToArray();
        var remote=people.Where(w=>w.TacticalTileId==other).OrderBy(w=>w.Id.Value).ToArray();
        if(!local.Any(w=>w.Id==worker) || prior.Witness.Timeline.Any(s=>
            !people.Any(w=>w.Id==s.Worker && w.TacticalTileId==s.Node && s.Activity==w.Activity)) ||
            people.Any(w=>prior.Witness.Timeline.Where(s=>s.Worker==w.Id)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro))!=1_000_000UL))
            throw new InvalidOperationException("Require unchanged full-turn stationary census.");
        var demand=prior.Witness.Settlement.Demand;
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        if(items.Length!=20 || items.Any(i=>prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)==0UL || prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            throw new InvalidOperationException("Require complete integer-cargo catalog.");
        if(planned is not null && planned.Values.Any(i=>!items.Contains(i)))
            throw new ArgumentException("Unconfigured planned commodity.");
        bool Produces(PhysicalWorkerRuntimeRecord w)=>w.Activity==PhysicalWorkerActivity.Producing ||
            planned?.ContainsKey(w.Id)==true;
        int localProducers=local.Count(Produces);
        int remoteProducers=remote.Count(Produces);
        var selected=local.Single(w=>w.Id==worker);
        bool idle=!Produces(selected);
        CommodityId? incumbent=idle?null:planned is not null && planned.TryGetValue(worker,out var item)?item:selected.Commodity;
        int alternatives=items.Length-(idle?0:1);
        int quotes=checked(localProducers+alternatives*(localProducers+(idle?1:0))+remoteProducers);
        // Include the idle incumbent in the possible arm count.
        long bound=checked(2L*(alternatives+1)*items.Length*SuefTwoNodeSequentialMarket.MaxLotsPerCommodity);
        if(maxQuotes<quotes || maxLots<bound)throw new InvalidOperationException("Bilateral quote or lot budget exceeded.");
        ulong rate=session.TerritorialDirectRate(new SuefFounderStep(owner,worker,node,other));
        uint tax=prior.Witness.Settlement.TaxRates.Single(t=>t.Civilization==owner).GrossRevenueBasisPoints;
        var rank=SuefTerritorialLocalMarginal.Rank(opening,primary,projection,demand,owner,node,worker,maxQuotes-remoteProducers,planned:planned);
        var r=remote[0];
        var fixedOther=SuefTerritorialLocalMarginal.Baseline(opening,primary,projection,demand,owner,other,r.Id,
            Math.Max(1,remoteProducers),planned);
        var baseline=rank.Alternatives.First().Reading;
        var ld=baseline.Items.ToDictionary(i=>i.Item,i=>i.DemandMicro);
        var rd=fixedOther.Items.ToDictionary(i=>i.Item,i=>i.DemandMicro);
        SuefTerritorialBilateralClose Close(IReadOnlyList<SuefTerritorialMarginalWorker> a,
            IReadOnlyList<SuefTerritorialMarginalWorker> b)
        {
            ulong Supply(IReadOnlyList<SuefTerritorialMarginalWorker> p,CommodityId i)=>
                p.Where(w=>w.Item==i).Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro));
            var goods=items.Select(i=>SuefTwoNodeSequentialMarket.Evaluate(new(i,ld[i],rd[i],Supply(a,i),Supply(b,i)),
                owner,node,other,rate,tax,prior.Witness.CyclePolicy.Cargo.CargoMicro(i,1_000_000UL)/1_000_000UL)??throw new InvalidOperationException("Bilateral lot not admissible.")).ToArray();
            var diets=new List<SuefLocalGrowthDiet>();
            void Diet(PhysicalWorkerRuntimeRecord[] residents,bool origin)
            {
                var presence=residents.Select(w=>(w.Id,1_000_000UL)).ToArray();
                var shares=goods.Where(g=>g.Input.Item.Value is >=3U and <=8U).ToDictionary(g=>g.Input.Item,g=>
                    FoundationSettledFoodIntake.Split(origin?g.OriginReceivedMicro:g.DestinationReceivedMicro,presence)
                        .ToDictionary(s=>s.Worker,s=>s.Quantity));
                diets.AddRange(residents.Select(w=>new SuefLocalGrowthDiet(w.Id,FoundationRootNutritionFixedPoint.Evaluate(
                    1_000_000UL,shares.Select(s=>new FoundationRootNutritionInput(s.Key,s.Value[w.Id],
                        nutrition.SubsistenceMicroPerWholeGood)),nutrition.BetaNumerator,nutrition.BetaDenominator).EfficiencyMicro)));
            }
            Diet(local,true);Diet(remote,false);
            return new(Array.AsReadOnly(goods),diets.AsReadOnly(),
                goods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.OperatingResultScaled),goods.Sum(g=>g.SequentialLots));
        }
        SuefTerritorialBilateralOption Option(CommodityId? item,IReadOnlyList<SuefTerritorialMarginalWorker> a)
        {
            var first=Close(a,fixedOther.Before);
            var h=first.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            SuefTerritorialMarginalWorker[] Next(IReadOnlyList<SuefTerritorialMarginalWorker> p)=>p.Select(w=>w with
                {GoodsMicro=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(w.TechnicalOutputMicro,1_000_000UL,h[w.Worker]))}).ToArray();
            return new(item,first,Close(Next(a),Next(fixedOther.Before)));
        }
        var options=new List<SuefTerritorialBilateralOption>{Option(incumbent,baseline.Before)};
        options.AddRange(rank.Alternatives.Where(a=>a.IsAdmissible(worker)).Select(a=>Option(a.Item,a.Reading.After)));
        long lots=options.Sum(o=>(long)o.First.Lots+o.Second.Lots);
        if(lots>bound)throw new InvalidOperationException("Bilateral lot bound violated.");
        return new(opening.Revision,rate,options.AsReadOnly(),rank.QuoteCount+fixedOther.QuoteCount,bound,lots);
    }
}
