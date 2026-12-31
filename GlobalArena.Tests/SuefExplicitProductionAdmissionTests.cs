using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefExplicitProductionAdmissionTests
{
    [Fact]
    public void CommissioningAndArrivalDoNotAutomaticallyAdmitWorkerToProduction()
    {
        const ulong seed=104729UL,u=1_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var rules=config.Rules with {Logistics=SuefBasicStructuralCalibration.GroundReference(config.Rules.Logistics)};
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration).PrepareConservedLakes();
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000,allowVerifiedTierHydrology:true,allowConservedLakes:true);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var legacy=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition,unassignedFounders:true);
        var genesis=source.Current;
        Assert.All(legacy.Current.Workers.Workers,w=>Assert.Equal(PhysicalWorkerActivity.Producing,w.Activity));
        Assert.All(genesis.Workers.Workers,w=>
        {
            Assert.Equal(PhysicalWorkerActivity.Other,w.Activity);
            Assert.Equal(PhysicalWorkerOccupation.Unassigned,w.Occupation);
            var previous=legacy.Current.Workers.Workers.Single(p=>p.Id==w.Id);
            Assert.Equal(previous.TacticalTileId,w.TacticalTileId);
            Assert.Equal(previous.Owner,w.Owner);
        });
        var provider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(u,u/2),agriculturalLadder:SuefBasicStructuralCalibration.Ladder(4),
            passiveExploration:true,wildConstructionCollection:true,wildTravelCollection:true,explicitProductionAdmission:true);
        var time=rules.Time with {PhysicalGroundEffort=true};
        var policy=rules.Cycle with {ExactCivilianMarket=true,ExperimentalShorelineMarket=true};
        var occupied=genesis.Workers.Workers.Select(w=>w.TacticalTileId!.Value).ToHashSet();
        CommodityId Crop(PhysicalTacticalTileId tile)=>provider.Primary.Crops.Values
            .OrderByDescending(c=>provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput)
            .ThenBy(c=>c.Value).First();
        var choices=genesis.Workers.Workers.SelectMany(w=>
        {
            var home=w.TacticalTileId!.Value;
            var scout=SuefMovementExplorationCandidate.FromPreparedFault(world,home);
            return scout.KnownTiles.Where(t=>!occupied.Contains(t)&&scout.KnownLandEdgeAt(home,t).HasValue)
                .Select(t=>(Worker:w,Home:home,Away:t,Duration:time.DurationPhysicalMicro(provider.GroundEffort(scout.KnownLandEdgeAt(home,t)!.Value))))
                .Where(c=>c.Duration<u/2&&provider.Primary.Quote(c.Away,PhysicalWorkerOccupation.Agriculture,Crop(c.Away)).WholeTurnOutput>0UL);
        }).OrderBy(c=>c.Worker.Id.Value).ThenBy(c=>c.Away.FineStrategicCellId.Value).ToArray();
        Assert.NotEmpty(choices);
        var site=choices[0];var worker=site.Worker;var owner=worker.Owner;

        // Actual turn zero: no fabricated previous market, no automatic
        // close, and no grant. Branch first actions from identical genesis.
        var initialHash=new CanonicalWorldStateHasher().Compute(genesis);
        SuefProvincePlayerSession OpenGenesis()=>new(source,time,provider,rules.Settlement,policy,4096,owner);
        var zero=OpenGenesis();
        var view0=zero.Read();
        Assert.Equal(0UL,view0.Snapshot.Turn);
        Assert.Equal(initialHash,view0.OpeningHash);
        Assert.Equal(BigInteger.Zero,view0.Snapshot.CashScaled);
        Assert.False(view0.CanPurchaseWorker);
        Assert.Empty(view0.Snapshot.OwnProductiveProjects);
        Assert.Empty(view0.Snapshot.OwnCapital);
        Assert.Empty(view0.Snapshot.ProvincialSales);
        Assert.Single(view0.Snapshot.Workers);
        Assert.Equal(PhysicalWorkerActivity.Other,view0.Snapshot.Workers.Single().Activity);
        Assert.Equal(PhysicalWorkerOccupation.Unassigned,view0.Snapshot.Workers.Single().Occupation);
        var map0=zero.Map(1_000_000L);
        Assert.Equal(0UL,map0.Turn);Assert.Empty(map0.TradeSegments);Assert.Empty(map0.ProductiveAssets);
        Assert.Same(map0,zero.Map(1_000_000L));
        Assert.Contains(site.Away,zero.MoveChoices(worker.Id));
        var cultivation=Assert.Single(zero.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Cultivate);
        Assert.True(cultivation.Affordable);Assert.Equal(0UL,cultivation.MoneyMicro);
        Assert.DoesNotContain(zero.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Produce);
        zero.ValidateWorkerContext(initialHash,cultivation);
        Assert.Throws<InvalidOperationException>(()=>zero.Submit(initialHash,Array.Empty<SuefFounderStep>(),purchases:1UL));
        Assert.Throws<ArgumentException>(()=>zero.SubmitWorkerContext(initialHash,cultivation with {MoneyMicro=1UL}));
        Assert.Same(view0,zero.Read());Assert.Same(map0,zero.Map(1_000_000L));
        var cultivated=zero.SubmitWorkerContext(initialHash,cultivation);
        var directCultivated=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:new[]{worker.Id});
        Assert.Equal(directCultivated.Hash,cultivated.OpeningHash);
        Assert.Equal(1UL,cultivated.Snapshot.Turn);
        Assert.True(Assert.Single(cultivated.Snapshot.OwnProductiveProjects).IsActivated);
        Assert.Throws<InvalidOperationException>(()=>zero.SubmitWorkerContext(initialHash,cultivation));
        var idleZero=OpenGenesis();
        var idleFirst=idleZero.Submit(initialHash,Array.Empty<SuefFounderStep>());
        Assert.Equal(1UL,idleFirst.Snapshot.Turn);
        Assert.Empty(idleFirst.Snapshot.OwnProductiveProjects);
        Assert.Equal(SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true).Hash,idleFirst.OpeningHash);
        var moveZero=OpenGenesis();
        var firstMove=new SuefFounderStep(owner,worker.Id,site.Home,site.Away);
        var movedFirst=moveZero.Submit(initialHash,new[]{firstMove});
        Assert.Equal(site.Away,Assert.Single(movedFirst.Snapshot.Workers).Tile);
        Assert.Equal(1UL,movedFirst.Snapshot.Turn);
        Assert.Equal(SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            new[]{firstMove},hybridRegional:true).Hash,movedFirst.OpeningHash);
        Assert.Same(genesis,source.Current);
        Assert.Equal(initialHash,new CanonicalWorldStateHasher().Compute(genesis));

        // Gameplay opt-in: same construction close and same native
        // Produce receipt as the manual two-command flow. No extra turn
        // or work is synthesized. Movement supersedes the follow-up.
        SuefProvincePlayerSession OpenAutomatic(SuefRecomposedCalendarProvider p)
            =>new(source,time,p,rules.Settlement,policy,4096,owner,autoCultivationProduction:true);
        var automatic=OpenAutomatic(provider);
        var overrideMove=OpenAutomatic(provider);
        var manual=OpenGenesis();
        var autoBuilt=automatic.SubmitWorkerContext(initialHash,cultivation);
        var overrideBuilt=overrideMove.SubmitWorkerContext(initialHash,cultivation);
        var manualBuilt=manual.SubmitWorkerContext(initialHash,cultivation);
        Assert.Equal(directCultivated.Hash,autoBuilt.OpeningHash);
        Assert.Equal(autoBuilt.OpeningHash,manualBuilt.OpeningHash);
        Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(autoBuilt.Snapshot.Workers).Activity);
        var autoChoice=Assert.IsType<SuefWorkerContextChoice>(automatic.PendingCultivationProduction(worker.Id));
        Assert.Equal(SuefWorkerContextAction.Produce,autoChoice.Action);
        Assert.Contains(autoChoice,automatic.WorkerContextChoices(worker.Id));
        Assert.Throws<InvalidOperationException>(()=>automatic.SubmitWorkerContexts(initialHash,Array.Empty<SuefWorkerContextChoice>()));
        Assert.Throws<ArgumentException>(()=>automatic.SubmitWorkerContext(autoBuilt.OpeningHash,autoChoice with {MoneyMicro=1UL}));
        Assert.Same(autoBuilt,automatic.Read());
        Assert.Equal(autoChoice,automatic.PendingCultivationProduction(worker.Id));
        var autoOperating=automatic.SubmitWorkerContexts(autoBuilt.OpeningHash,Array.Empty<SuefWorkerContextChoice>());
        var manualOperating=manual.SubmitWorkerContext(manualBuilt.OpeningHash,autoChoice);
        Assert.Equal(manualOperating.OpeningHash,autoOperating.OpeningHash);
        Assert.Equal(2UL,autoOperating.Snapshot.Turn);
        Assert.Equal(PhysicalWorkerActivity.Producing,Assert.Single(autoOperating.Snapshot.Workers).Activity);
        Assert.Null(automatic.PendingCultivationProduction(worker.Id));
        var autoNext=automatic.SubmitWorkerContexts(autoOperating.OpeningHash,Array.Empty<SuefWorkerContextChoice>());
        Assert.Equal(manual.SubmitWorkerContexts(manualOperating.OpeningHash,Array.Empty<SuefWorkerContextChoice>()).OpeningHash,autoNext.OpeningHash);
        var left=overrideMove.SubmitWorkerContexts(overrideBuilt.OpeningHash,Array.Empty<SuefWorkerContextChoice>(),new[]{firstMove});
        Assert.Equal(directCultivated.Advance(new[]{firstMove}).Hash,left.OpeningHash);
        Assert.Null(overrideMove.PendingCultivationProduction(worker.Id));
        Console.WriteLine("GA_PLAYABILITY01_CULTIVATION construction_parity=true production_parity=true override=true rollback=true");

        Console.WriteLine($"GA_ECON_GROWTH15_GENESIS seed={seed} owner={owner.Value} initial=0 cultivation=1 collection=1 movement=1 replay=true");

        // Deliberately longer first cultivation: force a pending project
        // using the actual geography and existing half-time wild policy.
        // This is a laboratory duration, not a change to the startup recipe.
        var longProvider=new SuefRecomposedCalendarProvider(consumers,enableMaintenance:true,naturalCollectionCandidate:true,
            laborCultivation:new(u,u),agriculturalLadder:SuefBasicStructuralCalibration.Ladder(4),
            passiveExploration:true,wildConstructionCollection:true,wildTravelCollection:true,explicitProductionAdmission:true);
        SuefProvincePlayerSession OpenLong()=>new(source,time,longProvider,rules.Settlement,policy,4096,owner);
        var persistent=OpenLong();var interrupted=OpenLong();
        var autoLong=OpenAutomatic(longProvider);
        var start=Assert.Single(persistent.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Cultivate);
        var partial=persistent.SubmitWorkerContext(initialHash,start);
        Assert.Equal(partial.OpeningHash,interrupted.SubmitWorkerContext(initialHash,start).OpeningHash);
        var pendingProject=Assert.Single(partial.Snapshot.OwnProductiveProjects);
        Assert.False(pendingProject.IsActivated);
        Assert.Equal(u/2,pendingProject.CompletedWorkMicro);
        Assert.Equal(pendingProject.Id,persistent.ActiveProductiveOrder(worker.Id)!.Value);
        var continuation=new FoundationProductiveWorkerAssignment(worker.Id,pendingProject.Id);
        var directPartial=SuefProvinceStationaryPublication.Publish(source,time,longProvider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:new[]{worker.Id});
        Assert.Equal(directPartial.Hash,partial.OpeningHash);
        var autoPartial=autoLong.SubmitWorkerContext(initialHash,start);
        Assert.Equal(partial.OpeningHash,autoPartial.OpeningHash);
        Assert.Null(autoLong.PendingCultivationProduction(worker.Id));
        // A stale request must not cancel the continuing assignment.
        Assert.Throws<InvalidOperationException>(()=>persistent.Submit(initialHash,Array.Empty<SuefFounderStep>()));
        Assert.Equal(pendingProject.Id,persistent.ActiveProductiveOrder(worker.Id)!.Value);
        var completed=persistent.Submit(partial.OpeningHash,Array.Empty<SuefFounderStep>());
        var directComplete=directPartial.Advance(productiveConstruction:new[]{continuation});
        Assert.Equal(directComplete.Hash,completed.OpeningHash);
        Assert.True(Assert.Single(completed.Snapshot.OwnProductiveProjects).IsActivated);
        Assert.Null(persistent.ActiveProductiveOrder(worker.Id));
        Assert.Equal(PhysicalWorkerActivity.Other,Assert.Single(completed.Snapshot.Workers).Activity);
        var stationary=persistent.Submit(completed.OpeningHash,Array.Empty<SuefFounderStep>());
        Assert.Equal(directComplete.Advance().Hash,stationary.OpeningHash);
        var autoComplete=autoLong.SubmitWorkerContexts(autoPartial.OpeningHash,Array.Empty<SuefWorkerContextChoice>());
        Assert.Equal(completed.OpeningHash,autoComplete.OpeningHash);
        var afterLong=Assert.IsType<SuefWorkerContextChoice>(autoLong.PendingCultivationProduction(worker.Id));
        var autoLongOperating=autoLong.Submit(autoComplete.OpeningHash,Array.Empty<SuefFounderStep>());
        Assert.Equal(directComplete.Advance(occupationOrders:new[]{new SuefLocalOccupationOrder(owner,worker.Id,
            afterLong.Target.Node,afterLong.Occupation,afterLong.Commodity)}).Hash,autoLongOperating.OpeningHash);
        Assert.Null(autoLong.PendingCultivationProduction(worker.Id));

        // Replacing construction by movement leaves a real unfinished
        // project in the world; return does not silently resume the order.
        var interruptedMove=interrupted.Submit(partial.OpeningHash,new[]{firstMove});
        Assert.Equal(directPartial.Advance(new[]{firstMove}).Hash,interruptedMove.OpeningHash);
        Assert.Null(interrupted.ActiveProductiveOrder(worker.Id));
        Assert.Equal(u/2,Assert.Single(interruptedMove.Snapshot.OwnProductiveProjects).CompletedWorkMicro);
        var returningMove=new SuefFounderStep(owner,worker.Id,site.Away,site.Home);
        var returnedHome=interrupted.Submit(interruptedMove.OpeningHash,new[]{returningMove});
        Assert.Equal(site.Home,Assert.Single(returnedHome.Snapshot.Workers).Tile);
        Assert.Null(interrupted.ActiveProductiveOrder(worker.Id));
        Assert.Equal(u/2,Assert.Single(returnedHome.Snapshot.OwnProductiveProjects).CompletedWorkMicro);
        var resume=Assert.Single(interrupted.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.ContinueConstruction);
        Assert.Equal(pendingProject.Id,resume.ProjectId!.Value);
        Assert.Equal(0UL,resume.MoneyMicro);
        var resumed=interrupted.SubmitWorkerContext(returnedHome.OpeningHash,resume);
        Assert.True(Assert.Single(resumed.Snapshot.OwnProductiveProjects).IsActivated);
        Assert.Null(interrupted.ActiveProductiveOrder(worker.Id));
        Console.WriteLine($"GA_ECON_GROWTH16_PERSIST worker={worker.Id.Value} first={pendingProject.CompletedWorkMicro} total={pendingProject.RequiredWorkMicro} completed={completed.Snapshot.Turn} resumed={resumed.Snapshot.Turn} replay=true");

        var first=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true,laborCultivation:genesis.Workers.Workers.Select(w=>w.Id).ToArray());
        // A separate genuine collecting opening exercises the HUD's
        // zero-cash cultivation action without inventing a project ID.
        var collecting=SuefProvinceStationaryPublication.Publish(source,time,provider,rules.Settlement,policy,4096,
            hybridRegional:true);
        var context=new SuefProvincePlayerSession(collecting,owner);
        var virgin=Assert.Single(context.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Cultivate);
        Assert.Equal(1,virgin.NextLevel);Assert.Equal(0UL,virgin.MoneyMicro);Assert.True(virgin.Affordable);
        Assert.Empty(context.WorkerContextChoices(genesis.Workers.Workers.First(w=>w.Owner!=owner).Id));
        Assert.DoesNotContain(context.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Produce);
        var beforeContext=context.Read();
        context.ValidateWorkerContext(beforeContext.OpeningHash,virgin);
        Assert.Same(beforeContext,context.Read());
        Assert.Throws<ArgumentException>(()=>context.SubmitWorkerContext(beforeContext.OpeningHash,virgin with {MoneyMicro=1UL}));
        Assert.Same(beforeContext,context.Read());
        var builtContext=context.SubmitWorkerContext(beforeContext.OpeningHash,virgin);
        var builtDirect=collecting.Advance(laborCultivation:new[]{worker.Id});
        Assert.Equal(builtDirect.Hash,builtContext.OpeningHash);
        Assert.Throws<InvalidOperationException>(()=>context.SubmitWorkerContext(beforeContext.OpeningHash,virgin));
        Assert.DoesNotContain(context.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Cultivate);
        var produce=Assert.Single(context.WorkerContextChoices(worker.Id),c=>c.Action==SuefWorkerContextAction.Produce);
        Assert.Equal(site.Home,produce.Target.Node);
        var operated=context.SubmitWorkerContext(builtContext.OpeningHash,produce);
        Assert.Equal(builtDirect.Advance(occupationOrders:new[]{new SuefLocalOccupationOrder(owner,worker.Id,
            site.Home,produce.Occupation,produce.Commodity)}).Hash,operated.OpeningHash);
        Console.WriteLine($"GA_ECON_GROWTH12_CONTEXT owner={owner.Value} worker={worker.Id.Value} cultivate_work={virgin.WorkMicro} cash={virgin.MoneyMicro} replay=true");
        Assert.Contains(site.Home,SuefProductiveInfrastructureAdmission.CapitalizedTiles(first.State));
        Assert.Empty(first.Specialization.Rows);
        Assert.Equal(PhysicalWorkerActivity.Other,first.State.Workers.Workers.Single(w=>w.Id==worker.Id).Activity);
        var order=new SuefLocalOccupationOrder(owner,worker.Id,site.Home,PhysicalWorkerOccupation.Agriculture,Crop(site.Home));
        var others=first.State.Workers.Workers.Where(w=>w.Id!=worker.Id)
            .Select(w=>new SuefLocalOccupationOrder(w.Owner,w.Id,w.TacticalTileId!.Value,
                PhysicalWorkerOccupation.Agriculture,Crop(w.TacticalTileId!.Value))).ToArray();
        var noOrder=SuefPhysicalCalendar.EvaluateRecomposed(first.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,first,occupationOrders:others);
        Assert.DoesNotContain(noOrder.Calendar.Production,r=>r.Worker==worker.Id);
        Assert.DoesNotContain(noOrder.NaturalCollection,r=>r.Worker==worker.Id);
        Assert.All(others,o=>Assert.Contains(noOrder.Timeline,t=>t.Worker==o.Worker&&t.Activity==PhysicalWorkerActivity.Producing));
        var idle=first.Advance(occupationOrders:others);
        Assert.Null(idle.Specialization.Read(site.Home));
        Assert.Equal(idle.Hash,first.Advance(occupationOrders:others).Hash);
        Assert.Throws<ArgumentException>(()=>idle.Advance(occupationOrders:new[]{order with {Owner=others[0].Owner}}));
        Assert.Throws<ArgumentException>(()=>idle.Advance(occupationOrders:new[]{order with {Node=site.Away}}));
        Assert.Throws<InvalidOperationException>(()=>idle.Advance(occupationOrders:new[]{order with
            {Occupation=PhysicalWorkerOccupation.Forestry,Commodity=new CommodityId(1U)}}));
        Assert.Equal(idle.Hash,new CanonicalWorldStateHasher().Compute(idle.State));
        var admittedPhysical=SuefPhysicalCalendar.EvaluateRecomposed(idle.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,idle,occupationOrders:new[]{order});
        var admittedRow=Assert.Single(admittedPhysical.Calendar.Production,r=>r.Worker==worker.Id);
        Assert.Equal(order.Commodity,admittedRow.Commodity);Assert.Equal(u,(ulong)admittedRow.EffortMicro);
        var admitted=idle.Advance(occupationOrders:new[]{order});
        Assert.Equal(admitted.Hash,idle.Advance(occupationOrders:new[]{order}).Hash);
        Assert.Equal(order.Commodity,admitted.Specialization.Read(site.Home)!.Item);
        Assert.Equal(PhysicalWorkerActivity.Producing,admitted.State.Workers.Workers.Single(w=>w.Id==worker.Id).Activity);
        var continuedPhysical=SuefPhysicalCalendar.EvaluateRecomposed(admitted.Fork(),Array.Empty<SuefFounderStep>(),time,
            rules.Settlement.Demand,provider,admitted);
        Assert.Contains(continuedPhysical.Timeline,t=>t.Worker==worker.Id&&t.Activity==PhysicalWorkerActivity.Producing);
        var continued=admitted.Advance();
        Assert.Equal(continued.Hash,admitted.Advance().Hash);
        var move=new SuefFounderStep(owner,worker.Id,site.Home,site.Away);
        var away=continued.Advance(new[]{move});
        Assert.Equal(site.Away,away.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
        Assert.Equal(PhysicalWorkerActivity.Other,away.State.Workers.Workers.Single(w=>w.Id==worker.Id).Activity);
        Assert.Throws<InvalidOperationException>(()=>away.Advance(occupationOrders:new[]{order with {Node=site.Away,Commodity=Crop(site.Away)}}));
        var back=new SuefFounderStep(owner,worker.Id,site.Away,site.Home);
        var returning=SuefPhysicalCalendar.EvaluateRecomposed(away.Fork(),new[]{back},time,rules.Settlement.Demand,provider,away);
        Assert.DoesNotContain(returning.Timeline,t=>t.Worker==worker.Id&&t.Activity==PhysicalWorkerActivity.Producing);
        Assert.DoesNotContain(returning.NaturalCollection,r=>r.Worker==worker.Id&&r.Node==site.Home);
        Assert.Contains(returning.NaturalCollection,r=>r.Worker==worker.Id&&r.Node==site.Away);
        var returned=away.Advance(new[]{back});
        Assert.Equal(site.Home,returned.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId!.Value);
        Assert.Equal(PhysicalWorkerActivity.Other,returned.State.Workers.Workers.Single(w=>w.Id==worker.Id).Activity);
        Assert.Equal(returned.Hash,away.Advance(new[]{back}).Hash);
        var readmitted=returned.Advance(occupationOrders:new[]{order});
        Assert.Equal(PhysicalWorkerActivity.Producing,readmitted.State.Workers.Workers.Single(w=>w.Id==worker.Id).Activity);
        Assert.Equal(readmitted.Hash,returned.Advance(occupationOrders:new[]{order}).Hash);
        Assert.Equal(readmitted.Hash,new CanonicalWorldStateHasher().Compute(readmitted.State));
        Assert.Equal(readmitted.Finance.GrossScaled,readmitted.Finance.FreightScaled+
            readmitted.Finance.Treasuries.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TotalScaled));
        Assert.Same(genesis,source.Current);
        Console.WriteLine($"GA_ECON_GROWTH10 seed={seed} worker={worker.Id.Value} entry={admitted.State.Revision} first_goods={admittedRow.ProducedMicro} return={returned.State.Revision} readmitted={readmitted.State.Revision} replay=true");
    }
}
