using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Diagnostic scale ladder using the actual coupled private publication.
// No reduced freight, invented rights, imported native cash or fine fallback.
public sealed class SuefProvinceCoupledG96ScaleTests
{
    [Fact]
    public void MeasureCoupledG96TurnsAndReportQualificationGates()
        =>Measure(false);

    // Same physical fixture and census as the historical coupled ladder.
    // Civilian-only is the actual opt-in player architecture: hybrid,
    // without experimental industrial/electrical operation.
    internal static void Measure(bool civilianOnly)
    {
        const ulong seed=104729UL;
        const int owners=20;
        const long gatewayBudget=4096;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,96,owners,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true,manualRoster:true);
        var rules=config.Rules;
        var setup=Stopwatch.StartNew();
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var reference=rules.Electrical!;
        var electric=new SuefElectricalPolicy(world.Topology.Parameters,reference.References,reference.ManualLineReference!,
            reference.DemandPerProducingWorkerMicro,reference.MaxRounds,reference.MaxPairChecks,true);
        // Existing experimental energy extension values, not calibrated
        // gameplay balance. Solar construction uses unmodified startup rates.
        var fuel=new SuefElectricalFuelPolicy(new[]{
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Thermal,
                FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal),1_000_000UL),
            new SuefElectricalFuelReference(FoundationGeneratorFamily.Nuclear,
                FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium),1_000_000UL)});
        var provider=civilianOnly?consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true):
            consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electric,electricalOperation:true,
            industrialConstructionRate:rules.IndustrialWorkMoneyMicro,industrialMaintenance:rules.IndustrialMaintenance,
            industrialEffects:rules.IndustrialEffects,electricalProductivityBonusMicro:500_000U,
            electricalFuel:fuel,dryCoolingFactorMicro:500_000U,
            electricalMaintenance:new SuefElectricalMaintenancePolicy(new CommodityId(2U),1_000_000UL,new(1UL,100UL)));
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var regions=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var board in donor.Boards.OrderBy(p=>p.Key.Value))
            foreach(var tile in board.Value)regions.TryAdd(tile,board.Key);
        Assert.Equal(1442,donor.Boards.Count);
        Assert.Equal(92_162,world.Topology.Cells.Count);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro,
            SuefFounderOpeningCatalogue.Profile(SuefFounderOpeningStyle.Mixed,seed));
        var census=SuefProvinceEconomicBaselineTests.BuildMatchedCensus(world,provider.Primary,regions,founders.Workers,50,out int nonlocal);
        Assert.Equal(1000,census.Length);
        Console.WriteLine($"GA_PROVINCE_ECON07G1_SETUP seed={seed} physical=96 strategic=12 owners={owners} workers={census.Length} nonlocal_placements={nonlocal} setup_ms={setup.ElapsedMilliseconds} freight_divisor=1 gateway_budget={gatewayBudget} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} processors={Environment.ProcessorCount}");
        if(civilianOnly)
            Console.WriteLine($"GA_ECON_PERF02_SETUP seed={seed} model=CurrentParent physical=96 regional=12 owners={owners} workers={census.Length} nonlocal_placements={nonlocal} setup_ms={setup.ElapsedMilliseconds} energy=false industry=false runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} processors={Environment.ProcessorCount}");
        foreach(var mode in civilianOnly?new[]{"hybrid"}:new[]{"coarse","refined","hybrid"})
        {
        bool refined=mode=="refined",hybrid=mode=="hybrid";
        int completed=0,blocked=0,attempted=0;
        foreach(int perOwner in new[]{1,5,15,30,50})
        {
            var workers=census.GroupBy(w=>w.Owner).SelectMany(g=>g.OrderBy(w=>w.Id.Value).Take(perOwner))
                .OrderBy(w=>w.Id.Value).ToArray();
            Assert.Equal(owners*perOwner,workers.Length);
            var source=SuefNewGame.ComposeFaultExploration(consumers,
                new SuefRecomposedFounderPlacement(consumers,new PhysicalWorkerRuntimeState(workers,true,true)),
                config.Roster,rules.Nutrition);
            var genesis=source.Current;
            var initial=new CanonicalWorldStateHasher().Compute(genesis);
            SuefProvinceStationaryPublication? accepted=null;
            for(ulong cycle=1;cycle<=3;cycle++)
            {
                attempted++;
                var opening=accepted;
                var funding=new List<SuefElectricalFundingOrder>();
                var work=new List<SuefElectricalWorkOrder>();
                if(!civilianOnly&&cycle==2)
                    PlanEarnedGrid(opening!,world,electric,funding,work);
                SuefProvinceStationaryPublication Run()=>opening is null?
                    SuefProvinceStationaryPublication.Publish(source,rules.Time,provider,rules.Settlement,policy,gatewayBudget,refineEconomicSites:refined,hybridRegional:hybrid):
                    opening.Advance(electricalFunding:funding,electricalWork:work);
                var status="qualified";
                SuefProvinceStationaryPublication? result=null;
                IReadOnlyList<FoundationTurnProfiler.Sample> phases;
                long us,bytes;
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                var gcBefore=GC.GetTotalPauseDuration();
                using(var profiler=FoundationTurnProfiler.Begin(true)!)
                {
                    long start=Stopwatch.GetTimestamp(),before=GC.GetAllocatedBytesForCurrentThread();
                    try{result=Run();}
                    catch(InvalidOperationException e) when(e.Message.StartsWith("Provincial close blocked:",StringComparison.Ordinal)||
                        e.Message.StartsWith("Provincial aquatic qualification exceeds explicit gateway target budget.",StringComparison.Ordinal)||
                        e.Message=="Electrical dispatch pair-check budget exceeded.")
                    {
                        status="blocked:"+e.Message.Replace(' ','_');
                    }
                    us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                    phases=profiler.Read();
                }
                long gcUs=(long)(GC.GetTotalPauseDuration()-gcBefore).TotalMicroseconds;
                int d0=GC.CollectionCount(0)-g0,d1=GC.CollectionCount(1)-g1,d2=GC.CollectionCount(2)-g2;
                if(civilianOnly)
                {
                    Console.WriteLine($"GA_ECON_PERF02_TURN workers={workers.Length} cycle={cycle} us={us} alloc={bytes} gc0={d0} gc1={d1} gc2={d2} gc_pause_us={gcUs} status={status}");
                    foreach(var phase in phases)
                        Console.WriteLine($"GA_ECON_PERF02_PHASE workers={workers.Length} cycle={cycle} phase={phase.Phase} calls={phase.Calls} us={phase.ElapsedMicroseconds} alloc={phase.AllocatedBytes}");
                }
                foreach(var phase in phases.Where(p=>p.Phase.StartsWith("province.",StringComparison.Ordinal)))
                    Console.WriteLine($"GA_PROVINCE_ECON07G4_PHASE mode={mode} workers={workers.Length} cycle={cycle} phase={phase.Phase} calls={phase.Calls} us={phase.ElapsedMicroseconds} alloc={phase.AllocatedBytes}");
                Assert.Same(genesis,source.Current);
                Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(source.Current));
                if(opening is not null)Assert.Equal(opening.Hash,new CanonicalWorldStateHasher().Compute(opening.State));
                if(result is null)
                {
                    blocked++;
                    Console.WriteLine($"GA_PROVINCE_ECON07G4_TURN mode={mode} workers={workers.Length} cycle={cycle} turn_us={us} turn_alloc={bytes} status={status}");
                    // Unprofiled matched diagnostic, not a fallback.
                    if(!refined&&!hybrid&&cycle==1UL&&status.StartsWith("blocked:Provincial_close_blocked:_unsold_output.",StringComparison.Ordinal))
                        SuefProvinceCoupledViabilityAudit.Read(source,provider,rules.Time,rules.Settlement,policy,regions,gatewayBudget);
                    Assert.Equal(initial,new CanonicalWorldStateHasher().Compute(source.Current));
                    break; // no fictitious accepted state after a blocked close
                }
                completed++;
                accepted=result;
                Assert.Equal(cycle,accepted.State.Revision);
                Assert.Equal(cycle,accepted.Finance.Cycle);
                Assert.Equal(workers.Length,accepted.Consequences.Consumption.Nutrition!.Records.Count);
                Assert.Equal(owners,accepted.Consequences.Credits.Count);
                Assert.Equal(accepted.Finance.GrossScaled-accepted.Finance.FreightScaled,
                    accepted.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.TotalScaled));
                var grid=accepted.Electrical?.Close.Balance;
                if(civilianOnly)
                {
                    Assert.Null(accepted.Electrical);
                    ReadCivilian(accepted,config.Human,perOwner,cycle,workers.Length);
                }
                else
                {
                    Assert.NotNull(grid);
                    Assert.Equal(grid!.InjectedMicro,grid.DeliveredMicro+grid.LossMicro);
                }
                Assert.Equal(accepted.Hash,new CanonicalWorldStateHasher().Compute(accepted.State));
                Assert.Equal(accepted.Hash,Run().Hash); // profiler off, actual identical branch
                if(civilianOnly)
                    Console.WriteLine($"GA_ECON_PERF02_ACCEPT workers={workers.Length} cycle={cycle} domains={accepted.MarketDomains} pools={accepted.MarketPools} coarse_searches={accepted.CoarseSearches} regional_searches={accepted.RegionalSearches} regional_receipts={accepted.RegionalReceipts} water_goods={accepted.WaterGoods} gross={accepted.Finance.GrossScaled} replay=true finance=true");
                var active=accepted.State.Treasury.SuefElectricalProjects.Count(p=>p.Activated);
                Console.WriteLine($"GA_PROVINCE_ECON07G4_TURN mode={mode} workers={workers.Length} cycle={cycle} turn_us={us} turn_alloc={bytes} domains={accepted.MarketDomains} pools={accepted.MarketPools} coarse_searches={accepted.CoarseSearches} regional_searches={accepted.RegionalSearches} regional_receipts={accepted.RegionalReceipts} funded_projects={funding.Count} active_projects={active} generators={grid?.Supply.Count??0} consumers={grid?.Demand.Count??0} lines={grid?.Lines.Count??0} pair_checks={grid?.EvaluatedPairs??0} route_searches={grid?.RouteSearches??0} energy_delivered={grid?.DeliveredMicro??0} water_goods={accepted.WaterGoods} gross={accepted.Finance.GrossScaled} status={status} replay=true");
            }
        }
        Assert.Equal(attempted,completed+blocked);
        Console.WriteLine($"GA_PROVINCE_ECON07G4_SUMMARY mode={mode} attempted={attempted} qualified={completed} blocked={blocked} no_fallback=true");
        // This is a diagnostic, not authorization for activation. Keep all
        // explicit blocked results visible; unforeseen errors fail normally.
        if(civilianOnly)
            Console.WriteLine($"GA_ECON_PERF02_SUMMARY attempted={attempted} qualified={completed} blocked={blocked} no_fallback=true");
        if(refined||hybrid)
            Assert.Equal(15,completed); // candidate qualification, not just diagnostic execution
        else
            Assert.True(completed>0,"No coupled G96 close qualified at unmodified freight rates.");
        }
    }

    private static void ReadCivilian(SuefProvinceStationaryPublication accepted,CivilizationId owner,int perOwner,ulong cycle,int workers)
    {
        // This is a separate read envelope, not a second close or Godot FPS
        // benchmark. Do not materialize a fresh map on every read: the
        // actual viewer retains cartography across accepted revisions.
        var player=new SuefProvincePlayerSession(accepted,owner);
        long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
        var view=player.Read();
        var selected=view.Snapshot.Workers[0].Worker;
        var moves=player.MoveChoices(selected);
        var sites=player.ConstructionChoices(selected);
        long alloc=GC.GetAllocatedBytesForCurrentThread()-bytes;
        long us=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        Assert.Equal(perOwner,view.Snapshot.Workers.Count);
        Assert.Equal(accepted.Hash,view.OpeningHash);
        Assert.Equal(cycle,view.Snapshot.Turn);
        Assert.All(moves,t=>Assert.Contains(t,view.Snapshot.Tiles.Select(row=>row.Tile)));
        Assert.All(sites,s=>Assert.Equal(selected,s.Worker));
        Console.WriteLine($"GA_ECON_PERF02_PLAYER workers={workers} cycle={cycle} own={perOwner} disclosed={view.Snapshot.Tiles.Count} moves={moves.Count} sites={sites.Count} us={us} alloc={alloc}");
    }

    private static void PlanEarnedGrid(SuefProvinceStationaryPublication opening,SuefPreparedFaultWorld world,
        SuefElectricalPolicy policy,List<SuefElectricalFundingOrder> funding,List<SuefElectricalWorkOrder> work)
    {
        var solar=policy.References.Single(r=>r.Family==FoundationGeneratorFamily.Solar);
        var line=policy.ManualLineReference!;
        var session=opening.Fork();
        ulong generator=0;
        foreach(var group in opening.State.Workers.Workers.GroupBy(w=>w.Owner).OrderBy(g=>g.Key.Value))
        {
            var owner=group.Key;
            var residents=group.Where(w=>w.TacticalTileId.HasValue).ToDictionary(w=>w.TacticalTileId!.Value);
            var eligible=residents.Values.Where(w=>SuefNaturalGeneration.Factor(FoundationGeneratorFamily.Solar,
                w.TacticalTileId!.Value,null,world.NaturalEnergy)>0).OrderBy(w=>w.Id.Value).ToArray();
            if(eligible.Length==0)continue;
            var worker=eligible[0];
            var node=worker.TacticalTileId!.Value;
            var budget=opening.State.Treasury.Get(owner).CashScaled;
            if(budget<GlobalArenaMoneyScale.FromMoneyMicro(solar.ReferenceCapitalMoneyMicro))continue;
            // Prefer an actual known crossing between two resident
            // workers, otherwise build local generation only. No grants.
            var crossing=session.KnownLand(owner).Crossings.Where(c=>c.A==node||c.B==node)
                .Where(c=>residents.ContainsKey(c.A==node?c.B:c.A))
                .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).FirstOrDefault();
            funding.Add(new(owner,node,null,FoundationGeneratorFamily.Solar,solar.ReferenceCapitalMoneyMicro));
            work.Add(new(worker.Id,++generator,null));
            if(crossing.Edge.IsValid&&budget>=GlobalArenaMoneyScale.FromMoneyMicro(checked(solar.ReferenceCapitalMoneyMicro+line.CapitalMoneyMicro)))
            {
                var builder=residents[crossing.A==node?crossing.B:crossing.A];
                funding.Add(new(owner,null,crossing.Edge,null,line.CapitalMoneyMicro));
                work.Add(new(builder.Id,null,crossing.Edge));
            }
        }
    }
}
