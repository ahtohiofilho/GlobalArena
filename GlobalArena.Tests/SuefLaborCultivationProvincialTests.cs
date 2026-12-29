using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLaborCultivationProvincialTests
{
    [Fact]
    public void BuildFromZeroCashAndCollectThenOperateInActualHybridCloses()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules;
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var rb=SuefBasicRevenueReference.Read(consumers,rules.Settlement.Demand);
        var nominal=rb.CreateLadder(2,4,1,2).Levels[0];
        const ulong work=500_000UL;
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(nominal,work));
        var opening=source.Current;var worker=opening.Workers.Workers.First();
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        Assert.False(opening.Treasury.IsInitialized);Assert.Empty(opening.ProductiveInfrastructure.Projects);
        var orders=new[]{worker.Id};
        var calendar=SuefPhysicalCalendar.EvaluateRecomposed(source,Array.Empty<SuefFounderStep>(),time,rules.Settlement.Demand,provider,laborCultivation:orders);
        var project=Assert.Single(calendar.Ending.ProductiveInfrastructure.Projects);
        Assert.True(project.IsActivated);Assert.Equal(work,project.CompletedWorkMicro);Assert.Equal(0UL,project.FundedMoneyMicro);
        Assert.Equal(nominal,project.LaborCapitalMoneyMicro);
        var building=Assert.Single(calendar.Timeline,s=>s.Worker==worker.Id&&s.ProductiveProjectId.HasValue);
        var food=Assert.Single(calendar.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.Equal((uint)work,building.DurationMicro);Assert.Equal((uint)work,food.StartMicro);
        Assert.Equal(1_000_000UL,work+food.DurationMicro);
        Assert.False(calendar.Ending.Treasury.IsInitialized);
        Assert.DoesNotContain(calendar.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        SuefProvinceStationaryPublication Run()=>SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:orders);
        var first=Run();Assert.Equal(first.Hash,Run().Hash);
        Assert.Equal(1UL,first.State.Revision);Assert.Empty(first.Specialization.Rows);
        Assert.Equal(BigInteger.Zero,first.State.Treasury.Get(worker.Owner).TotalInfrastructureInvestmentScaled);
        var asset=first.State.ProductiveInfrastructure.Read(project.Target);
        Assert.Equal(nominal,asset.ActivatedCapitalMoneyMicro);
        Assert.Equal(nominal,SuefCapitalRead.Productive(first.State,asset));
        var secondCalendar=SuefPhysicalCalendar.EvaluateRecomposed(first.Fork(),Array.Empty<SuefFounderStep>(),time,rules.Settlement.Demand,provider,first);
        Assert.DoesNotContain(secondCalendar.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.Contains(secondCalendar.Timeline,s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        Assert.True(secondCalendar.Calendar.Production.Single(r=>r.Worker==worker.Id).ProducedMicro>0UL);
        var second=first.Advance();Assert.Equal(second.Hash,first.Advance().Hash);
        Assert.Equal(2UL,second.State.Revision);
        Assert.NotNull(second.Specialization.Read(project.Target.Node));
        Assert.Equal(BigInteger.Zero,second.State.Treasury.Get(worker.Owner).TotalInfrastructureInvestmentScaled);
        Assert.Equal(second.Hash,new CanonicalWorldStateHasher().Compute(second.State));
        Assert.Throws<InvalidOperationException>(()=>first.Advance(laborCultivation:orders));
        Assert.Same(opening,source.Current);Assert.Empty(opening.ProductiveInfrastructure.Projects);
        Console.WriteLine($"GA_ECON_GENESIS01B seed=104729 nominal={nominal} work={work} collected={food.CollectedMicro} next_output={secondCalendar.Calendar.Production.Single(r=>r.Worker==worker.Id).ProducedMicro} paid=0 replay=true");
    }
}
