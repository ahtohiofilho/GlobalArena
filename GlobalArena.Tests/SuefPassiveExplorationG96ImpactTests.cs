using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Matched actual hybrid closes, not a detached expanded-knowledge graph.
// Synthetic starting census is a scale fixture, not demographic gameplay.
public sealed class SuefPassiveExplorationG96ImpactTests
{
    [Fact]
    public void MeasureActualPassiveDiscoveryAndTradeAcrossG96CivilianCensus()
    {
        const ulong seed=104729UL,u=1_000_000UL,horizon=9UL;
        const int owners=20;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,owners,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true,manualRoster:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var setup=Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        Assert.Equal(92_162,world.Topology.Cells.Count);Assert.Equal(1442,donor.Boards.Count);
        var ladder=SuefBasicStructuralCalibration.Ladder(4);
        SuefRecomposedCalendarProvider Provider(bool passive)=>new(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(u,u/2),agriculturalLadder:ladder,groundLadder:ladder,
            paidPrimaryLadders:new Dictionary<CommodityId,FoundationCapitalInvestmentLadder>{{new CommodityId(1U),ladder},{new CommodityId(2U),ladder}},
            passiveExploration:passive);
        var providers=new[]{Provider(false),Provider(true)};
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Mixed,seed));
        var census=SuefProvinceEconomicBaselineTests.BuildMatchedCensus(world,providers[0].Primary,regions,founders.Workers,15,out int nonlocal);
        Assert.Equal(300,census.Length);
        Console.WriteLine($"GA_EXPLORATION_PASSIVE03_SETUP seed={seed} physical=96 regional=12 owners={owners} max_workers={census.Length} nonlocal_placements={nonlocal} setup_ms={setup.ElapsedMilliseconds} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} processors={Environment.ProcessorCount} synthetic_census=true");
        foreach(int perOwner in new[]{1,5,15})
        {
            var workers=census.GroupBy(w=>w.Owner).SelectMany(g=>g.OrderBy(w=>w.Id.Value).Take(perOwner)).OrderBy(w=>w.Id.Value).ToArray();
            Assert.Equal(owners*perOwner,workers.Length);
            var source=SuefNewGame.ComposeFaultExploration(consumers,
                new SuefRecomposedFounderPlacement(consumers,new PhysicalWorkerRuntimeState(workers,true,true)),
                config.Roster,rules.Nutrition);
            var genesis=source.Current;
            var initial=new CanonicalWorldStateHasher().Compute(genesis);
            // Only genuinely viable sites receive labor cultivation; a
            // synthetic census does not entitle barren sites to output.
            var cultivation=workers.Where(w=>providers[0].Primary.SupportsTarget(
                new FoundationProductiveTarget(w.TacticalTileId!.Value,FoundationProductiveActivity.Agriculture)))
                .Select(w=>w.Id).ToArray();
            Assert.NotEmpty(cultivation);
            var workerOwners=workers.ToDictionary(w=>w.Id,w=>w.Owner);
            var roster=genesis.Civilizations.Civilizations;
            var residents=workers.Select(w=>(w.Owner,Tile:w.TacticalTileId!.Value)).ToArray();
            var accepted=new SuefProvinceStationaryPublication?[2];
            var previousKnown=roster.ToDictionary(o=>o,o=>genesis.SuefExploration!.KnownByOwner(o).ToHashSet());
            long[] warmUs=new long[2],warmAlloc=new long[2];
            int warmCount=0;
            for(ulong cycle=1;cycle<=horizon;cycle++)
            {
                // Alternate measurement order; setup and replay are not
                // included in measured publication time/allocations.
                for(int offset=0;offset<2;offset++)
                {
                    int mode=(offset+(int)(cycle%2UL))%2;
                    var prior=accepted[mode];var provider=providers[mode];
                    SuefProvinceStationaryPublication Run()=>prior is null?
                        SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
                            hybridRegional:true,laborCultivation:cultivation):prior.Advance();
                    SuefProvinceStationaryPublication result;
                    IReadOnlyList<FoundationTurnProfiler.Sample> phases;
                    long us,alloc;
                    using(var profiler=FoundationTurnProfiler.Begin(true)!)
                    {
                        long start=Stopwatch.GetTimestamp(),bytes=GC.GetAllocatedBytesForCurrentThread();
                        result=Run();
                        us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                        alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
                        phases=profiler.Read();
                    }
                    Assert.Equal(cycle,result.State.Revision);Assert.Equal(cycle,result.Finance.Cycle);
                    Assert.Equal(workers.Length,result.State.Workers.Workers.Count);
                    Assert.Equal(workers.Length,result.Consequences.Consumption.Nutrition!.Records.Count);
                    Assert.Equal(result.Finance.GrossScaled,result.Finance.FreightScaled+
                        result.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
                    Assert.Equal(result.Hash,new CanonicalWorldStateHasher().Compute(result.State));
                    if(cycle is 4UL or 5UL or 8UL or 9UL)Assert.Equal(result.Hash,Run().Hash);
                    if(prior is not null)Assert.Equal(prior.Hash,new CanonicalWorldStateHasher().Compute(prior.State));
                    Assert.Same(genesis,source.Current);
                    Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(source.Current));
                    var exploration=result.State.SuefExploration!;
                    var known=roster.ToDictionary(o=>o,o=>exploration.KnownByOwner(o).ToHashSet());
                    if(mode==1)
                    {
                        Assert.NotNull(exploration.Passive);
                        foreach(var owner in roster)Assert.True(previousKnown[owner].IsSubsetOf(known[owner]));
                        previousKnown=known;
                        // No movement: every occupied site's clock advances
                        // one turn regardless of its actual productivity.
                        Assert.Equal(workers.Length,exploration.Passive!.Clocks.Count);
                        Assert.All(exploration.Passive.Clocks,c=>Assert.Equal(cycle*u,c.AgeMicro));
                    }
                    else Assert.Null(exploration.Passive);
                    Assert.All(exploration.Observations,o=>Assert.Single(o.VisitedTiles));
                    int sellerTiles=known.Values.Sum(k=>k.Count);
                    int foreignSites=known.Sum(k=>residents.Count(r=>r.Owner!=k.Key&&k.Value.Contains(r.Tile)));
                    ulong cargo=roster.SelectMany(o=>result.ReadPlayerTradeLoads(o)).Aggregate(0UL,(sum,r)=>checked(sum+r.CargoMicro));
                    var nutrition=result.Consequences.Consumption.Nutrition!;
                    bool Food(CommodityId item)=>item.Value is >=3U and <=8U;
                    var supply=result.Finance.Producers.Where(r=>Food(r.Dispatch.Lot.Commodity))
                        .GroupBy(r=>(r.Dispatch.Lot.Owner,r.Dispatch.Lot.Commodity))
                        .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.Dispatch.GoodsMicro)));
                    var intake=nutrition.Intake.Where(r=>Food(r.Commodity))
                        .GroupBy(r=>(Owner:workerOwners[r.Worker],r.Commodity))
                        .ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro)));
                    // Conservative realized import lower bound, not a
                    // reconstructed seller-to-worker pairing. Domestic
                    // food output can only cover up to its own quantity.
                    ulong importFloor=intake.Aggregate(0UL,(sum,r)=>
                    {
                        ulong domestic=supply.GetValueOrDefault(r.Key);
                        return checked(sum+(r.Value>domestic?r.Value-domestic:0UL));
                    });
                    ulong food=supply.Values.Aggregate(0UL,(sum,v)=>checked(sum+v));
                    var h=nutrition.Records.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.EfficiencyMicro);
                    int zero=nutrition.Records.Count(r=>r.EfficiencyMicro.IsZero);
                    var cash=result.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.CashScaled);
                    var passivePhase=phases.Where(q=>q.Phase=="province.passive_exploration").ToArray();
                    Assert.Equal(mode,passivePhase.Length);
                    Console.WriteLine($"GA_EXPLORATION_PASSIVE03_TURN workers={workers.Length} mode={(mode==0?"control":"passive")} cycle={cycle} cultivated={cultivation.Length} us={us} alloc={alloc} passive_us={passivePhase.Sum(q=>q.ElapsedMicroseconds)} passive_alloc={passivePhase.Sum(q=>q.AllocatedBytes)} seller_tiles={sellerTiles} foreign_sites={foreignSites} domains={result.MarketDomains} pools={result.MarketPools} searches={result.RegionalSearches} receipts={result.RegionalReceipts} cargo={cargo} food={food} food_import_floor={importFloor} h_sum={h} h_zero={zero} freight={result.Finance.FreightScaled} cash={cash}");
                    // Cycle 4 reveals radius 2 after its market, cycle 5
                    // first uses it. Cycle 9 first uses radius 3.
                    if(cycle is 5UL or 6UL or 7UL or 9UL)
                    {warmUs[mode]+=us;warmAlloc[mode]+=alloc;}
                    accepted[mode]=result;
                }
                var control=accepted[0]!;var passive=accepted[1]!;
                int ordinary=roster.Sum(o=>control.State.SuefExploration!.KnownByOwner(o).Count);
                int expanded=roster.Sum(o=>passive.State.SuefExploration!.KnownByOwner(o).Count);
                if(cycle<=4UL)
                {
                    Assert.Equal(control.Finance.GrossScaled,passive.Finance.GrossScaled);
                    Assert.Equal(control.Finance.FreightScaled,passive.Finance.FreightScaled);
                    Assert.Equal(control.Finance.Treasuries.ToArray(),passive.Finance.Treasuries.ToArray());
                    Assert.Equal(control.Consequences.Consumption.Nutrition!.Records.ToArray(),passive.Consequences.Consumption.Nutrition!.Records.ToArray());
                }
                if(cycle<4UL)Assert.Equal(ordinary,expanded);
                else Assert.True(expanded>ordinary);
                if(cycle is 5UL or 6UL or 7UL or 9UL)warmCount++;
            }
            Console.WriteLine($"GA_EXPLORATION_PASSIVE03_SUMMARY workers={workers.Length} closes={2*horizon} sample_count={warmCount} control_mean_us={warmUs[0]/warmCount} passive_mean_us={warmUs[1]/warmCount} control_mean_alloc={warmAlloc[0]/warmCount} passive_mean_alloc={warmAlloc[1]/warmCount} replay=true no_fallback=true");
        }
    }
}
