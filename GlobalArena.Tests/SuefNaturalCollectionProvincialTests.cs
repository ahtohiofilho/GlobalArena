using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefNaturalCollectionProvincialTests
{
    [Fact]
    public void ActualHybridReceiptsSettleOnlyCollectedFoodAndApplyPriorNutrition()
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
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true);
        var opening=source.Current;
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        SuefProvinceStationaryPublication? prior=null;
        for(ulong turn=1;turn<=3;turn++)
        {
            var session=prior?.Fork()??source;
            var calendar=SuefPhysicalCalendar.EvaluateRecomposed(session,Array.Empty<SuefFounderStep>(),time,rules.Settlement.Demand,provider,prior);
            Assert.Equal(opening.Workers.Workers.Count,calendar.NaturalCollection.Count);
            Assert.DoesNotContain(calendar.Timeline,s=>s.Activity==PhysicalWorkerActivity.Producing);
            Assert.Equal((ulong)opening.Workers.Workers.Count*1_000_000UL,calendar.Calendar.TotalPresenceMicro);
            ulong total=calendar.NaturalCollection.Aggregate(0UL,(sum,r)=>checked(sum+r.CollectedMicro));
            Assert.Equal(total,calendar.Market.TotalActiveCapacityMicroPerTurn);
            Assert.Equal(total,calendar.Calendar.TotalProductionMicro);
            foreach(var row in calendar.NaturalCollection)
            {
                var person=session.Current.Workers.Workers.Single(w=>w.Id==row.Worker);
                var h=session.Current.HumanEfficiency!.ReadProductionEfficiency(person,session.Current.Treasury.LastSettledEconomicCycleOrdinal);
                Assert.Equal(h,row.EfficiencyMicro);
                Assert.Equal(SuefNaturalFoodCollection.Quantity(row.NaturalWholeTurnOutputMicro,row.DurationMicro,h),row.CollectedMicro);
            }
            SuefProvinceStationaryPublication Run()=>prior is null?
                SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,hybridRegional:true):
                prior.Advance();
            var close=Run();Assert.Equal(close.Hash,Run().Hash);
            Assert.Equal(turn,close.State.Revision);
            Assert.Empty(close.Specialization.Rows);
            Assert.Empty(close.State.ProductiveInfrastructure.Projects);
            Assert.All(close.State.Workers.Workers,w=>Assert.Equal(PhysicalWorkerActivity.Other,w.Activity));
            var nutrition=close.Consequences.Consumption.Nutrition!;
            Assert.Equal(turn,nutrition.SourceCycle);
            Assert.Equal(total,nutrition.Intake.Aggregate(0UL,(sum,r)=>checked(sum+r.ConsumedMicro)));
            Assert.Equal(nutrition.Records.ToArray(),close.State.HumanEfficiency!.Records.ToArray());
            Console.WriteLine($"GA_ECON_CAPITAL03B_CLOSE turn={turn} collected={total} intake={total} gross={close.Finance.GrossScaled} cash={close.State.Treasury.Accounts.Aggregate(BigInteger.Zero,(sum,a)=>sum+a.CashScaled)} specialized=0 replay=true");
            prior=close;
        }
        Assert.Same(opening,source.Current);
        Assert.Throws<ArgumentException>(()=>SuefRecomposedFirstPublication.Publish(source,Array.Empty<SuefFounderStep>(),time,provider,rules.Settlement,rules.Cycle));
    }
}
