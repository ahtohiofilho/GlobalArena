using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefGenesisInitialDynamicsTests
{
    // Deterministic laboratory strategies, not AI behavior or balance targets.
    // Compare actual accepted closes with unchanged nutrition/market laws.
    [Theory]
    [InlineData(104729UL,"collect")]
    [InlineData(104729UL,"half_build")]
    [InlineData(104729UL,"explore_then_build")]
    [InlineData(104729UL,"full_build")]
    [InlineData(1618033UL,"collect")]
    [InlineData(1618033UL,"half_build")]
    public void ObserveInitialCivilianEconomyWithoutArtificialSurvivalFloors(ulong seed,string scenario)
    {
        const ulong whole=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var opening=source.Current;
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        ulong nominal=rb.CreateLadder(2,4,1,2).Levels[0];
        ulong required=scenario=="full_build"?whole:whole/2;
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(nominal,required));
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var people=opening.Workers.Workers.OrderBy(w=>w.Id.Value).ToArray();
        var workerIds=people.Select(w=>w.Id).ToArray();
        Assert.False(opening.Treasury.IsInitialized);
        Assert.Empty(opening.ProductiveInfrastructure.Projects);
        ulong Natural(PhysicalTacticalTileId tile)=>provider.Primary.Crops.Values
            .Max(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput);

        // One real out-and-back route, chosen once from the founder's
        // known traversable neighbors, no artificial movement clock.
        // Prefer lower natural yield, but don't demand a particular map.
        var explorer=people[0];var origin=explorer.TacticalTileId!.Value;
        PhysicalTacticalTileId destination=origin;
        ulong travelMicro=0;
        if(scenario=="explore_then_build")
        {
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,origin);
            var occupied=people.Select(w=>w.TacticalTileId!.Value).ToHashSet();
            var options=scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(origin,t).HasValue)
                .Select(t=>(Tile:t,Duration:time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(origin,t)!.Value)),Yield:Natural(t)))
                .Where(r=>r.Duration>0UL&&r.Duration<whole&&r.Yield>0UL)
                .OrderBy(r=>r.Yield).ThenBy(r=>r.Tile.FineStrategicCellId.Value).ToArray();
            Assert.NotEmpty(options);
            destination=options[0].Tile;travelMicro=options[0].Duration;
            Console.WriteLine($"GA_ECON_GENESIS02_ROUTE seed={seed} origin_g={Natural(origin)} target_g={Natural(destination)} travel_micro={travelMicro}");
        }

        SuefProvinceStationaryPublication? prior=null;
        for(ulong turn=1;turn<=20;turn++)
        {
            var session=prior?.Fork()??source;
            var beginning=session.Current;
            var moving=scenario=="explore_then_build"&&turn<=4UL;
            var steps=moving?new[]{new SuefFounderStep(explorer.Owner,explorer.Id,turn%2UL==1UL?origin:destination,
                turn%2UL==1UL?destination:origin)}:Array.Empty<SuefFounderStep>();
            bool start=((scenario=="half_build"||scenario=="full_build")&&turn==1UL)||
                (scenario=="explore_then_build"&&turn==5UL);
            var starts=start?workerIds:Array.Empty<PhysicalWorkerId>();
            var physical=SuefPhysicalCalendar.EvaluateRecomposed(session,steps,time,rules.Settlement.Demand,provider,prior,
                laborCultivation:starts);
            Assert.Equal((ulong)people.Length*whole,physical.Calendar.TotalPresenceMicro);
            foreach(var group in physical.Timeline.GroupBy(s=>s.Worker))
                Assert.Equal(whole,group.Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)));
            foreach(var row in physical.NaturalCollection)
            {
                var person=beginning.Workers.Workers.Single(w=>w.Id==row.Worker);
                var h=beginning.HumanEfficiency!.ReadProductionEfficiency(person,beginning.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.Equal(h,row.EfficiencyMicro);
                Assert.Equal(Natural(row.Node),row.NaturalWholeTurnOutputMicro);
                Assert.Equal(SuefNaturalFoodCollection.Quantity(row.NaturalWholeTurnOutputMicro,row.DurationMicro,h),row.CollectedMicro);
                Assert.DoesNotContain(physical.Timeline,s=>s.Worker==row.Worker&&s.Activity==PhysicalWorkerActivity.Producing);
            }
            if(moving)
            {
                var travel=Assert.Single(physical.Timeline,s=>s.Worker==explorer.Id&&s.Activity==PhysicalWorkerActivity.Traveling);
                // Return duration is read from the actual calendar, not
                // assumed symmetric across different traversals.
                Assert.InRange((ulong)travel.DurationMicro,1UL,whole-1UL);
                if(turn==1UL)Assert.Equal(travelMicro,(ulong)travel.DurationMicro);
                var remainder=Assert.Single(physical.NaturalCollection,r=>r.Worker==explorer.Id);
                Assert.Equal(whole,(ulong)travel.DurationMicro+remainder.DurationMicro);
                Assert.Equal(steps[0].Target,remainder.Node);
            }
            if(start)
            {
                Assert.Equal(people.Length,physical.Ending.ProductiveInfrastructure.Projects.Count);
                Assert.All(physical.Ending.ProductiveInfrastructure.Projects,p=>
                {Assert.True(p.IsActivated);Assert.Equal(0UL,p.FundedMoneyMicro);Assert.Equal(required,p.CompletedWorkMicro);});
                Assert.DoesNotContain(physical.Timeline,s=>s.Activity==PhysicalWorkerActivity.Producing);
                Assert.Equal((ulong)people.Length*required,physical.Timeline.Where(s=>s.ProductiveProjectId.HasValue)
                    .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)));
            }
            SuefProvinceStationaryPublication Run()=>prior is null?
                SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
                    steps,hybridRegional:true,laborCultivation:starts):
                prior.Advance(steps,laborCultivation:starts);
            var close=Run();
            if(turn is 1UL or 2UL or 20UL)Assert.Equal(close.Hash,Run().Hash);
            Assert.Equal(turn,close.State.Revision);
            Assert.Equal(close.Hash,new CanonicalWorldStateHasher().Compute(close.State));
            var nutrition=close.Consequences.Consumption.Nutrition!;
            Assert.Equal(turn,nutrition.SourceCycle);
            Assert.Equal(people.Length,nutrition.Records.Count);
            Assert.Equal(nutrition.Records.ToArray(),close.State.HumanEfficiency!.Records.ToArray());
            ulong goods=physical.Calendar.TotalProductionMicro;
            ulong intake=nutrition.Intake.Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro));
            Assert.Equal(goods,intake);
            Assert.All(close.State.Treasury.Accounts,a=>Assert.Equal(BigInteger.Zero,a.TotalInfrastructureInvestmentScaled));
            if(scenario=="collect")Assert.Empty(close.Specialization.Rows);
            if(scenario=="full_build")
            {
                // No producer or external supply exists in this experiment.
                // The zero-efficiency fixed point is intentional, not a
                // mandate to manufacture food or remove canonical workers.
                Assert.Equal(0UL,goods);
                Assert.All(nutrition.Records,r=>Assert.Equal(BigInteger.Zero,r.EfficiencyMicro));
            }
            var efficiencies=nutrition.Records.Select(r=>r.EfficiencyMicro).ToArray();
            var collected=physical.NaturalCollection.Aggregate(0UL,(sum,r)=>checked(sum+r.CollectedMicro));
            var surviving=close.State.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated).Select(p=>p.Target).Distinct()
                .Aggregate(0UL,(sum,target)=>checked(sum+SuefCapitalRead.Productive(close.State,close.State.ProductiveInfrastructure.Read(target))));
            var cash=close.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled);
            if(turn is 1UL or 2UL or 4UL or 5UL or 6UL or 10UL or 20UL)
                Console.WriteLine($"GA_ECON_GENESIS02_CLOSE seed={seed} case={scenario} turn={turn} collected={collected} ordinary={goods-collected} intake={intake} h_min={efficiencies.Min()} h_max={efficiencies.Max()} h_sum={efficiencies.Aggregate(BigInteger.Zero,(sum,h)=>sum+h)} h_zero={efficiencies.Count(h=>h.IsZero)} cash_scaled={cash} capital={surviving} specialized={close.Specialization.Rows.Count}");
            prior=close;
        }
        Assert.Same(opening,source.Current);
        Assert.Empty(opening.ProductiveInfrastructure.Projects);
    }
}
