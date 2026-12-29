using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedProductiveCapitalTests
{
    [Fact]
    public void EarnedCashFundsActualWorkerTimeAndOnlyCommissionedOpeningCapitalProduces()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider();
        var empty=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var worker=first.State.Workers.Workers.OrderByDescending(w=>first.State.Treasury.Get(w.Owner).CashScaled).First();
        var node=worker.TacticalTileId!.Value;var owner=worker.Owner;
        var target=FoundationTerritorialProductionPolicy.Target(node,worker.Occupation!.Value,worker.Commodity);
        bool Allows(WorldState state,CivilizationId title,PhysicalTacticalTileId tile,PhysicalWorkerOccupation occupation,CommodityId item)
            =>SuefProductiveInfrastructureAdmission.Allows(state,provider.Primary,title,tile,occupation,item);
        bool OwnAllows(WorldState state)=>Allows(state,owner,node,worker.Occupation.Value,worker.Commodity);
        Assert.False(OwnAllows(source.Current));
        Assert.False(OwnAllows(first.State));
        var rate=rules.Logistics.ConstructionMoneyMicroPerWholeWork!.Value;
        ulong affordable=checked((ulong)(first.State.Treasury.Get(owner).CashScaled/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro));
        ulong funded=Math.Min(rate/2UL,affordable);
        Assert.True(funded>0UL);
        var order=new SuefProductiveFundingOrder(owner,target,funded);
        var pending=first.Advance(empty,new[]{order});
        var project=Assert.Single(pending.State.ProductiveInfrastructure.Projects);
        Assert.False(project.IsActivated);Assert.Equal(0UL,project.CompletedWorkMicro);
        Assert.Equal(funded,project.FundedMoneyMicro);
        Assert.Equal(FoundationConstructionWorkPolicy.RequiredWorkMicro(funded,rate),project.RequiredWorkMicro);
        Assert.Equal(0UL,provider.Primary.TileProductivityInputs(pending.State,owner,node,worker.Occupation.Value,worker.Commodity).Surviving);
        Assert.False(OwnAllows(pending.State));
        Assert.Equal(first.State.Treasury.Get(owner).CashScaled+pending.Close.Credits[owner]-GlobalArenaMoneyScale.FromMoneyMicro(funded),
            pending.State.Treasury.Get(owner).CashScaled);
        var assignment=new FoundationProductiveWorkerAssignment(worker.Id,project.Id);
        var built=pending.Advance(empty,productiveConstruction:new[]{assignment});
        var replay=pending.Advance(empty,productiveConstruction:new[]{assignment});
        Assert.Equal(built.Hash,replay.Hash);
        var activated=Assert.Single(built.State.ProductiveInfrastructure.Projects);
        Assert.True(activated.IsActivated);Assert.Equal(project.RequiredWorkMicro,activated.CompletedWorkMicro);
        var slice=Assert.Single(built.Close.Physical.Timeline,s=>s.ProductiveProjectId==project.Id);
        Assert.Equal((uint)project.RequiredWorkMicro,slice.DurationMicro);
        Assert.Equal(worker.Id,slice.Worker);
        var buildFood=SuefNaturalFoodCollection.ReadUninstalledRemainder(built.Close.Physical,provider.Primary);
        var residual=built.Close.Physical.Timeline.SingleOrDefault(s=>s.Worker==worker.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        if(residual is not null)
        {
            var food=Assert.Single(buildFood,r=>r.Worker==worker.Id);
            Assert.Equal(residual.StartMicro,food.StartMicro);
            Assert.Equal(residual.DurationMicro,food.DurationMicro);
            Assert.Equal((ulong)slice.DurationMicro+food.DurationMicro,1_000_000UL);
        }
        else Assert.DoesNotContain(buildFood,r=>r.Worker==worker.Id);
        Assert.Equal(0UL,provider.Primary.TileProductivityInputs(built.Close.Physical.Beginning,owner,node,worker.Occupation.Value,worker.Commodity).Surviving);
        Assert.Equal(funded,provider.Primary.TileProductivityInputs(built.State,owner,node,worker.Occupation.Value,worker.Commodity).Surviving);
        Assert.False(OwnAllows(built.Close.Physical.Beginning)); // no retroactive ordinary production
        Assert.True(OwnAllows(built.State));
        var foreign=config.Roster.Civilizations.First(o=>o!=owner);
        Assert.False(Allows(built.State,foreign,node,worker.Occupation.Value,worker.Commodity));
        Assert.False(Allows(built.State,owner,node,PhysicalWorkerOccupation.Forestry,provider.Primary.Wood));
        Assert.False(Allows(built.State,owner,node,PhysicalWorkerOccupation.Mining,provider.Primary.Stone));
        Assert.Equal(pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,
            built.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var operating=built.Advance(empty);
        var expected=SuefTileProductivityProjection.Project(built.State,provider.Primary,
            operating.Close.Physical.ProductionWorkers.ToDictionary(w=>w.Id),operating.Close.Physical.Timeline);
        Assert.Equal(expected,operating.Close.Physical.Calendar.Production.ToArray());
        Assert.DoesNotContain(SuefNaturalFoodCollection.ReadUninstalledRemainder(operating.Close.Physical,provider.Primary),r=>r.Worker==worker.Id);
        var people=operating.Close.Physical.ProductionWorkers.ToDictionary(w=>w.Id);
        var ownTimeline=operating.Close.Physical.Timeline.Where(s=>s.Worker==worker.Id).ToArray();
        Assert.Contains(ownTimeline,s=>s.Activity==PhysicalWorkerActivity.Producing);
        Assert.Throws<InvalidOperationException>(()=>SuefTileProductivityProjection.ProjectInstalled(
            pending.State,provider.Primary,people,ownTimeline));
        var installed= SuefTileProductivityProjection.ProjectInstalled(built.State,provider.Primary,people,ownTimeline);
        Assert.Equal(expected.Where(s=>s.Worker==worker.Id).ToArray(),installed);
        // Other founders have no installed asset; legacy control can still
        // produce, but the explicit installed-only witness must reject.
        Assert.Throws<InvalidOperationException>(()=>SuefTileProductivityProjection.ProjectInstalled(
            built.State,provider.Primary,people,operating.Close.Physical.Timeline));
        Assert.Equal(expected,SuefTileProductivityProjection.Project(built.State,provider.Primary,people,operating.Close.Physical.Timeline));
        Console.WriteLine("GA_ECON_CAPITAL02A_ADMISSION natural=false pending=false same_close=false commissioned=true foreign=false incompatible=false legacy_parity=true");
        Assert.Equal(operating.Hash,new CanonicalWorldStateHasher().Compute(operating.Fork().Current));
        Assert.Throws<InvalidOperationException>(()=>first.Advance(empty,new[]{order with {MoneyMicro=affordable+1UL}}));
        Assert.Throws<InvalidOperationException>(()=>built.Advance(empty,productiveConstruction:new[]{assignment}));
        Assert.False(first.State.ProductiveInfrastructure.IsInitialized);
        Assert.Equal(0UL,pending.State.ProductiveInfrastructure.Projects.Single().CompletedWorkMicro);
        Console.WriteLine($"GA_FAULT_PRODUCTIVE_CAPITAL funded={funded} work={project.RequiredWorkMicro} activated={activated.IsActivated} opening_stock={funded} revision={operating.State.Revision}");
    }
}
