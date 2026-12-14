using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTerritorialLocalMarginalTests
{
    [Fact]
    public void AddingProducerRepricesEveryIncumbentAndMatchesNativeSupply()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var game=config.Start();
        var geography=game.Geography;
        var rules=config.Rules;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var people=game.Session.Current.Workers.Workers.ToArray();
        var first=people.Single(w=>w.Owner==config.Human);
        var node=first.TacticalTileId!.Value;
        var next=people.Max(w=>w.Id.Value)+1UL;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(next),first.Owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            checked(first.DemandMultiplierMicro+3U),node,first.Occupation);
        var idle=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(next+1UL),first.Owner,first.CellId,
            first.Commodity,first.OutputMicroPerTurn,PhysicalWorkerActivity.Other,
            checked(first.DemandMultiplierMicro+3U),node,PhysicalWorkerOccupation.Unassigned);
        var founders=new PhysicalWorkerRuntimeState(people.Append(second).Append(idle),true,true);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,founders,rules.Nutrition);
        var opening=genesis.Current;
        var projection=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            territorialProduction:projection);
        SuefTerritorialMarginalReading Compare(int budget)=>SuefTerritorialLocalMarginal.Compare(
            opening,primary,projection,rules.Settlement.Demand,first.Owner,node,idle.Id,
            first.Occupation!.Value,first.Commodity,budget);
        Assert.Throws<InvalidOperationException>(()=>Compare(4));
        var estimate=Compare(5);
        Assert.Equal(5,estimate.QuoteCount);
        Assert.Equal(2,estimate.Before.Count);
        Assert.Equal(3,estimate.After.Count);
        foreach(var old in estimate.Before)
            Assert.True(estimate.After.Single(w=>w.Worker==old.Worker).GoodsMicro<old.GoodsMicro);
        var row=estimate.Items.Single(r=>r.Item==first.Commodity);
        Assert.True(row.AfterSupplyMicro>row.BeforeSupplyMicro);
        Assert.True(row.AfterSupplyMicro-row.BeforeSupplyMicro<estimate.After.Single(w=>w.Worker==idle.Id).GoodsMicro);
        Assert.True(estimate.GrossDeltaMicroSquared.Sign>0);
        Assert.Equal(estimate.GrossDeltaMicroSquared,row.GrossDeltaMicroSquared);
        var noChange=SuefTerritorialLocalMarginal.Compare(opening,primary,projection,rules.Settlement.Demand,
            first.Owner,node,first.Id,first.Occupation!.Value,first.Commodity,4);
        Assert.Equal(System.Numerics.BigInteger.Zero,noChange.GrossDeltaMicroSquared);
        Assert.Equal(noChange.Before.ToArray(),noChange.After.ToArray());

        SuefConsecutiveEconomicSession Session()=>new(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var stay=Session().Advance(Array.Empty<SuefFounderStep>());
        var moved=Session().Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{
            new SuefLocalOccupationOrder(first.Owner,idle.Id,node,first.Occupation!.Value,first.Commodity)});
        foreach(var item in estimate.Items)
        {
            ulong Supply(SuefFirstEconomicPublication close)=>close.Witness.Supply
                .Where(s=>s.Owner==first.Owner && s.Tile==node && s.Commodity==item.Item)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
            ulong Demand(SuefFirstEconomicPublication close)=>close.Witness.Demand
                .Where(d=>d.Owner==first.Owner && d.Tile==node && d.Commodity==item.Item)
                .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro));
            Assert.Equal(item.BeforeSupplyMicro,Supply(stay));
            Assert.Equal(item.AfterSupplyMicro,Supply(moved));
            Assert.Equal(item.DemandMicro,Demand(stay));
            Assert.Equal(item.DemandMicro,Demand(moved));
        }
        // A single baseline for all twenty alternatives, including zero
        // potential minerals. Every row matches the independent comparator.
        SuefTerritorialActivityRanking Rank(PhysicalWorkerId id,int budget)=>SuefTerritorialLocalMarginal.Rank(
            opening,primary,projection,rules.Settlement.Demand,first.Owner,node,id,budget);
        Assert.Throws<InvalidOperationException>(()=>Rank(idle.Id,61));
        var ranked=Rank(idle.Id,62);
        Assert.Equal(62,ranked.QuoteCount);
        Assert.Equal(20,ranked.Alternatives.Count);
        Assert.Equal(20,ranked.Alternatives.Select(a=>a.Item).Distinct().Count());
        foreach(var alternative in ranked.Alternatives)
        {
            var independent=SuefTerritorialLocalMarginal.Compare(opening,primary,projection,rules.Settlement.Demand,
                first.Owner,node,idle.Id,alternative.Role,alternative.Item,5);
            Assert.Equal(independent.Items.ToArray(),alternative.Reading.Items.ToArray());
            Assert.Equal(independent.After.ToArray(),alternative.Reading.After.ToArray());
            Assert.Equal(3,alternative.Reading.QuoteCount);
        }
        var best=ranked.Alternatives.Where(a=>a.IsAdmissible(idle.Id)&&a.Reading.GrossDeltaMicroSquared.Sign>0)
            .OrderByDescending(a=>a.Reading.GrossDeltaMicroSquared).First();
        Assert.Same(best,ranked.Improvement);
        var winningClose=Session().Advance(Array.Empty<SuefFounderStep>(),occupationOrders:new[]{
            new SuefLocalOccupationOrder(first.Owner,idle.Id,node,best.Role,best.Item)});
        foreach(var item in best.Reading.Items)
        {
            ulong supply=winningClose.Witness.Supply.Where(s=>s.Owner==first.Owner && s.Tile==node &&
                s.Commodity==item.Item).Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
            Assert.Equal(item.AfterSupplyMicro,supply);
        }
        Assert.Throws<InvalidOperationException>(()=>Rank(first.Id,39));
        var active=Rank(first.Id,40);
        Assert.Equal(19,active.Alternatives.Count);
        Assert.DoesNotContain(active.Alternatives,a=>a.Item==first.Commodity);
        Assert.Same(active.Alternatives.Where(a=>a.IsAdmissible(first.Id)&&a.Reading.GrossDeltaMicroSquared.Sign>0)
            .OrderByDescending(a=>a.Reading.GrossDeltaMicroSquared).FirstOrDefault(),active.Improvement);
        // The native boundary rounds each worker/node/item separately,
        // not the sum of the three worker numerators.
        var crop=estimate.Items.Single(r=>r.Item.Value==3U);
        ulong cropIntensity=rules.Settlement.Demand.IntensityMicroPerWorker(FoundationPhysicalDemandProfile.AgricultureProduction,crop.Item);
        ulong Individual(PhysicalWorkerRuntimeRecord w)=>
            checked((ulong)((UInt128)w.DemandMultiplierMicro*cropIntensity/1_000_000UL));
        ulong expected=checked(Individual(first)+Individual(second)+Individual(idle));
        ulong pooled=checked((ulong)((UInt128)(first.DemandMultiplierMicro+second.DemandMultiplierMicro+idle.DemandMultiplierMicro)
            *cropIntensity/1_000_000UL));
        Assert.Equal(3_750_006UL,expected);
        Assert.Equal(3_750_007UL,pooled);
        Assert.NotEqual(pooled,expected);
        Assert.Equal(expected,crop.DemandMicro);
        // Both closes reuse the exact technical quotes of their own
        // assignment; only actual food-derived H changes in close two.
        SuefTerritorialObjectiveReading Objectives(int budget,
            IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null)=>
            SuefTerritorialObjectivePreview.Compare(opening,primary,projection,rules.Settlement.Demand,
                first.Owner,node,idle.Id,budget,installed);
        Assert.Throws<InvalidOperationException>(()=>Objectives(61));
        var objectives=Objectives(62);
        Assert.Equal(62,objectives.QuoteCount);
        Assert.Null(objectives.Options[0].Item);
        Assert.Equal(1+ranked.Alternatives.Count(a=>a.IsAdmissible(idle.Id)),objectives.Options.Count);
        foreach(var option in objectives.Options)
        {
            var production=option.Item is { } chosen?
                ranked.Alternatives.Single(a=>a.Item==chosen).Reading.After:estimate.Before;
            var nextH=option.First.Diets.ToDictionary(d=>d.Worker,d=>d.EfficiencyMicro);
            Assert.Equal(3,nextH.Count);
            foreach(var good in option.First.Goods)
            {
                var producers=production.Where(w=>w.Item==good.Item).ToArray();
                Assert.Equal(producers.Aggregate(0UL,(sum,w)=>checked(sum+w.GoodsMicro)),good.ReceivedMicro);
                ulong expectedSecond=producers.Aggregate(0UL,(sum,w)=>checked(sum+(ulong)
                    FoundationRootNutritionFixedPoint.ProjectGoods(w.TechnicalOutputMicro,1_000_000UL,nextH[w.Worker])));
                Assert.Equal(expectedSecond,option.Second.Goods.Single(g=>g.Item==good.Item).ReceivedMicro);
            }
            Assert.Equal(option.First.GrossScaled-option.First.MaintenanceScaled,option.First.OperatingSurplusScaled);
            Assert.Equal(option.Second.GrossScaled-option.Second.MaintenanceScaled,option.Second.OperatingSurplusScaled);
        }
        Assert.Equal(objectives.Options.Max(o=>o.First.GrossScaled),objectives.Gross.First.GrossScaled);
        Assert.Equal(objectives.Options.Max(o=>o.TwoCloseSurplus),objectives.TwoCloseSurplus.TwoCloseSurplus);
        Assert.Equal(objectives.Options.Min(o=>o.ZeroNextH),objectives.NutritionAware.ZeroNextH);
        var stone=new CommodityId(2U);
        var withInstalled=Objectives(62,new[]{new FoundationPhysicalPresenceDemand(first.Owner,node,stone,100_000UL)});
        Assert.Equal(100_000UL+objectives.Options[0].First.Goods.Single(g=>g.Item==stone).DemandMicro,
            withInstalled.Options[0].First.Goods.Single(g=>g.Item==stone).DemandMicro);
        Assert.Throws<ArgumentException>(()=>Objectives(62,new[]{
            new FoundationPhysicalPresenceDemand(first.Owner,node,first.Commodity,1UL)}));

        // Original single-founder node: abandoning all crops for a viable
        // nonfood occupation yields no local food and zero next H.
        var single=SuefTerritorialObjectivePreview.Compare(game.Session.Current,primary,projection,
            rules.Settlement.Demand,first.Owner,node,first.Id,20);
        Assert.Equal(first.Commodity,single.Options[0].Item);
        Assert.True(single.Options[0].First.Diets.Single().EfficiencyMicro.Sign>0);
        var nonfood=single.Options.Where(o=>o.Item is { } i && (i.Value<3U || i.Value>8U)).ToArray();
        Assert.NotEmpty(nonfood);
        Assert.All(nonfood,o=>{
            Assert.Equal(1,o.ZeroNextH);
            Assert.All(o.Second.Goods,g=>Assert.Equal(0UL,g.ReceivedMicro));
        });
        Assert.Equal(0,single.NutritionAware.ZeroNextH);
        Assert.Same(opening,genesis.Current);
        Assert.Equal(0UL,opening.Revision);
    }
}
