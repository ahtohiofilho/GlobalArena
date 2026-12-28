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
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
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
        foreach(var mode in new[]{"coarse","refined","hybrid"})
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
                if(cycle==2)
                    PlanEarnedGrid(opening!,world,electric,funding,work);
                SuefProvinceStationaryPublication Run()=>opening is null?
                    SuefProvinceStationaryPublication.Publish(source,rules.Time,provider,rules.Settlement,policy,gatewayBudget,refineEconomicSites:refined,hybridRegional:hybrid):
                    opening.Advance(electricalFunding:funding,electricalWork:work);
                var status="qualified";
                SuefProvinceStationaryPublication? result=null;
                IReadOnlyList<FoundationTurnProfiler.Sample> phases;
                long us,bytes;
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
                var grid=accepted.Electrical!.Close.Balance;
                Assert.Equal(grid.InjectedMicro,grid.DeliveredMicro+grid.LossMicro);
                Assert.Equal(accepted.Hash,new CanonicalWorldStateHasher().Compute(accepted.State));
                Assert.Equal(accepted.Hash,Run().Hash); // profiler off, actual identical branch
                var active=accepted.State.Treasury.SuefElectricalProjects.Count(p=>p.Activated);
                Console.WriteLine($"GA_PROVINCE_ECON07G4_TURN mode={mode} workers={workers.Length} cycle={cycle} turn_us={us} turn_alloc={bytes} domains={accepted.MarketDomains} pools={accepted.MarketPools} coarse_searches={accepted.CoarseSearches} regional_searches={accepted.RegionalSearches} regional_receipts={accepted.RegionalReceipts} funded_projects={funding.Count} active_projects={active} generators={grid.Supply.Count} consumers={grid.Demand.Count} lines={grid.Lines.Count} pair_checks={grid.EvaluatedPairs} route_searches={grid.RouteSearches} energy_delivered={grid.DeliveredMicro} water_goods={accepted.WaterGoods} gross={accepted.Finance.GrossScaled} status={status} replay=true");
            }
        }
        Assert.Equal(attempted,completed+blocked);
        Console.WriteLine($"GA_PROVINCE_ECON07G4_SUMMARY mode={mode} attempted={attempted} qualified={completed} blocked={blocked} no_fallback=true");
        // This is a diagnostic, not authorization for activation. Keep all
        // explicit blocked results visible; unforeseen errors fail normally.
        if(refined||hybrid)
            Assert.Equal(15,completed); // candidate qualification, not just diagnostic execution
        else
            Assert.True(completed>0,"No coupled G96 close qualified at unmodified freight rates.");
        }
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
