using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedElectricalConstructionTests
{
    [Theory]
    [InlineData(false,false,false,false)]
    [InlineData(true,false,false,false)]
    [InlineData(true,true,false,false)]
    [InlineData(true,true,true,false)]
    [InlineData(true,true,false,true)]
    [InlineData(true,true,true,true)]
    public void ActualAcceptedConstructionUsesOwnCashAndWorkerTimeAndReplays(bool operation,bool productivity,bool fuel,bool cooling)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var genesis=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        // Explicit small test sizes, not new economic balance constants.
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,950_000U),1000UL,4,128L,true);
        var fuelPolicy=FuelPolicy();
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:operation,
            electricalProductivityBonusMicro:productivity?500_000U:null,electricalFuel:fuel?fuelPolicy:null,
            dryCoolingFactorMicro:cooling?500_000U:null);
        // Fast explicit test clock for the later real remote-worker arrival;
        // no change to the normal game travel policy.
        var clock=operation?rules.Time with {EffortUnitsPerTurn=uint.MaxValue}:rules.Time;
        var cycle=rules.Cycle with {ExactCivilianMarket=true};
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,clock,provider,rules.Settlement,cycle);
        if(productivity)VerifyProductivity(first,provider,config.Human,false);
        var host=new SuefRecomposedCivilianHost(first,config.Human,new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4));
        var player=new SuefRecomposedPlayerSession(host);
        var worker=first.State.Workers.Workers.Single(w=>w.Owner==config.Human);
        var foreign=first.State.Workers.Workers.First(w=>w.Owner!=config.Human);
        var node=worker.TacticalTileId!.Value;
        var crossing=first.Fork().KnownLand(config.Human).Crossings.Where(c=>c.A==node||c.B==node)
            .Where(c=>!operation||provider.Primary.Crops.Values.Any(item=>provider.Primary.Quote(
                c.A==node?c.B:c.A,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput>0UL))
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First();
        var edge=crossing.Edge;
        var target=crossing.A==node?crossing.B:crossing.A;
        Assert.True(world.NaturalEnergy.At(node).SolarMicro>0);
        Assert.True(first.State.Treasury.Get(config.Human).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2UL));
        Assert.Empty(first.State.Treasury.SuefElectricalProjects);
        Assert.NotNull(first.ProvincePresence);
        var initialView=player.Read();
        Assert.Empty(player.ElectricalChoices(foreign.Id));
        var choices=player.ElectricalChoices(worker.Id);
        var solar=Assert.Single(choices,c=>c.NewFunding&&c.Family==FoundationGeneratorFamily.Solar);
        Assert.Contains(choices,c=>c.NewFunding&&c.Node is null&&c.Edge==edge);
        Assert.Throws<ArgumentException>(()=>player.ValidateElectricalConstruction(first.Hash,foreign.Id,solar,1UL));
        Assert.Throws<ArgumentException>(()=>player.ValidateElectricalConstruction(first.Hash,worker.Id,solar,0UL));
        Assert.Throws<ArgumentException>(()=>player.ValidateElectricalConstruction(first.Hash,worker.Id,solar with {Node=target},1UL));
        player.ValidateElectricalConstruction(first.Hash,worker.Id,solar,1UL);
        Assert.Same(initialView,player.Read());
        Assert.Same(first,host.Current);
        if(operation)
        {
            var report=Assert.IsType<SuefPlayerElectricalReport>(initialView.Snapshot.ElectricalReport);
            Assert.Equal(first.State.Revision,report.SourceCycle);
            Assert.Equal(BigInteger.Zero,report.Totals.Energy.Available);
            Assert.Equal(new BigInteger(1000),report.Totals.Energy.Unmet);
            Assert.Equal(node,Assert.Single(report.Nodes).Node);
            Assert.Equal(first.ProvincePresence!.ProvinceOf(node),Assert.Single(report.Provinces).Province);
        }
        else Assert.Null(initialView.Snapshot.ElectricalReport);
        if(operation)
        {
            var initial=Assert.IsType<SuefElectricalTurn>(first.Close.Electrical);
            Assert.Empty(initial.Close.Balance.Supply);
            Assert.Empty(initial.Close.Sales);
            Assert.NotEmpty(initial.Close.Receipts);
        }
        else Assert.Null(first.Close.Electrical);
        var funding=new SuefElectricalFundingOrder[]{
            new(config.Human,node,null,FoundationGeneratorFamily.Solar,1UL),
            new(config.Human,null,edge,null,1UL)};
        var work=new SuefElectricalWorkOrder[]{new(worker.Id,1UL,null)};
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,
            electricalFunding:new[]{funding[0] with {Owner=foreign.Owner}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,
            electricalFunding:funding,electricalWork:new[]{work[0] with {Worker=foreign.Id}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,
            electricalFunding:funding,electricalWork:work.Concat(work).ToArray()));
        Assert.Same(first,host.Current);
        var read=player.Submit(first.Hash,none,electricalFunding:funding,electricalWork:work);
        var built=host.Current;
        if(productivity)VerifyProductivity(built,provider,config.Human,false);
        Assert.Equal(2UL,built.State.Revision);
        Assert.Equal(2,read.Snapshot.OwnElectricalProjects.Count);
        Assert.Equal(built.Close.Physical.Ending.Treasury.SuefElectricalProjects.ToArray(),
            built.State.Treasury.SuefElectricalProjects.ToArray());
        var projects=built.State.Treasury.SuefElectricalProjects;
        var plant=Assert.Single(projects,p=>p.GeneratorId==1UL);
        var line=Assert.Single(projects,p=>p.GeneratorId==0UL);
        Assert.True(plant.Activated);Assert.False(line.Activated);
        if(operation)
        {
            var commissioning=Assert.IsType<SuefElectricalTurn>(built.Close.Electrical);
            Assert.Empty(commissioning.Close.Balance.Supply);
            Assert.Empty(commissioning.Close.Sales);
            Assert.Empty(commissioning.Close.Balance.Lines);
        }
        Assert.Equal(500_000UL,plant.CompletedWorkMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2UL),
            built.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled-
            first.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        var slices=built.Close.Physical.Timeline.Where(s=>s.Worker==worker.Id).ToArray();
        Assert.Equal(2,slices.Length);Assert.Equal(500_000U,slices[0].DurationMicro);
        Assert.Equal(1UL,slices[0].ElectricalGeneratorId);
        Assert.Equal(PhysicalWorkerActivity.Other,slices[0].Activity);
        Assert.Equal(500_000U,slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing,slices[1].Activity);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,none,electricalWork:work));
        var pendingLine=Assert.Single(player.ElectricalChoices(worker.Id),c=>!c.NewFunding&&c.Node is null&&c.Edge==edge);
        Assert.Throws<InvalidOperationException>(()=>player.ValidateElectricalConstruction(first.Hash,worker.Id,pendingLine,0UL));
        Assert.Throws<ArgumentException>(()=>player.ValidateElectricalConstruction(built.Hash,worker.Id,pendingLine,1UL));
        player.ValidateElectricalConstruction(built.Hash,worker.Id,pendingLine,0UL);
        var finished=player.SubmitElectricalConstruction(built.Hash,worker.Id,pendingLine,0UL);
        Assert.DoesNotContain(player.ElectricalChoices(worker.Id),c=>c.Node is null&&c.Edge==edge);
        Assert.All(host.Current.State.Treasury.SuefElectricalProjects,p=>Assert.True(p.Activated));
        Assert.Equal(built.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled,
            host.Current.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        Assert.Equal(3UL,finished.Snapshot.Turn);
        if(operation)
        {
            var lineCommissioning=Assert.IsType<SuefElectricalTurn>(host.Current.Close.Electrical);
            Assert.NotEmpty(lineCommissioning.Close.Sales);
            Assert.Empty(lineCommissioning.Close.Balance.Lines);
            ulong capacity=1000UL*(ulong)world.NaturalEnergy.At(node).SolarMicro/1_000_000UL;
            Assert.Equal(capacity,Assert.Single(lineCommissioning.Close.Balance.Supply).Supply.AvailableMicro);
            var report=Assert.IsType<SuefPlayerElectricalReport>(finished.Snapshot.ElectricalReport);
            Assert.Empty(report.Lines); // completed now, not operational until next turn
            Assert.Equal(new BigInteger(capacity),report.Totals.Energy.Available);
            Assert.Equal(500UL,Assert.Single(lineCommissioning.Close.Receipts,
                row=>row.Demand.Demand.Site.Owner==config.Human).Demand.Demand.RequestedMicro);
        }
        var next=host.Current.Advance(none);
        Assert.Equal(host.Current.State.Treasury.SuefElectricalProjects.ToArray(),next.State.Treasury.SuefElectricalProjects.ToArray());
        if(operation)
        {
            if(productivity)VerifyProductivity(next,provider,config.Human,true);
            var stationary=Assert.IsType<SuefElectricalTurn>(next.Close.Electrical);
            Assert.Single(stationary.Close.Balance.Lines);
            Assert.Equal(0UL,stationary.Close.Balance.Lines[0].UsedMicro);
            Assert.Equal(1000UL,Assert.Single(stationary.Close.Receipts,
                row=>row.Demand.Demand.Site.Owner==config.Human).Demand.Demand.RequestedMicro);
            var moved=next.Advance(new[]{new SuefFounderStep(config.Human,worker.Id,node,target)});
            Assert.Equal(target,moved.State.Workers.Workers.Single(w=>w.Id==worker.Id).TacticalTileId);
            var grid=Assert.IsType<SuefElectricalTurn>(moved.Close.Electrical).Close;
            var receipt=Assert.Single(grid.Receipts,row=>row.Demand.Demand.Site.Owner==config.Human);
            Assert.Equal(target,receipt.Demand.Demand.Site.Node);
            Assert.True(receipt.Demand.DeliveredMicro>0UL);
            Assert.True(grid.Balance.LossMicro>0);
            Assert.True(Assert.Single(grid.Balance.Lines).UsedMicro>0UL);
            Assert.Equal(grid.Balance.InjectedMicro,grid.Balance.DeliveredMicro+grid.Balance.LossMicro);
            Assert.Equal(BigInteger.Zero,grid.Finances.Aggregate(BigInteger.Zero,(sum,f)=>sum+f.OperatingResultScaled));
            foreach(var f in grid.Finances)
            {
                var primary=moved.Close.Economic.Result.Accounting.Accounts.Single(a=>a.Civilization==f.Owner);
                Assert.Equal(primary.SellerNetScaled+primary.RevenueTaxScaled+primary.TollIncomeScaled+f.CreditScaled,
                    moved.Close.Credits[f.Owner]);
                var materialBurden=moved.Maintenance!.Buckets.Where(b=>b.Owner==f.Owner)
                    .Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
                Assert.Equal(materialBurden+f.BurdenScaled,
                    moved.State.Treasury.Get(f.Owner).TotalSuefMaintenanceDebitsScaled-
                    next.State.Treasury.Get(f.Owner).TotalSuefMaintenanceDebitsScaled);
                Assert.Equal(next.State.Treasury.Get(f.Owner).CashScaled+moved.Close.Credits[f.Owner]-materialBurden-f.BurdenScaled,
                    moved.State.Treasury.Get(f.Owner).CashScaled);
            }
            var report=Assert.IsType<SuefPlayerElectricalReport>(moved.ReadPlayer(config.Human).Snapshot.ElectricalReport);
            Assert.Equal(moved.State.Revision,report.SourceCycle);
            Assert.Equal(grid.Balance.InjectedMicro,report.Totals.Energy.Injected);
            Assert.Equal(grid.Balance.DeliveredMicro,report.Totals.Energy.Received);
            Assert.Equal(grid.Balance.LossMicro,report.Totals.Energy.OwnPlantLoss);
            Assert.Equal(receipt.Maintenance.BurdenScaled,report.Totals.PurchaseBurdenScaled);
            Assert.Equal(grid.Finances.Single(f=>f.Owner==config.Human).CreditScaled,report.Totals.RevenueScaled);
            Assert.Equal(2,report.Nodes.Count);
            Assert.Equal(new BigInteger(0),Assert.Single(report.Nodes,n=>n.Node==node).Totals.Energy.Demand);
            Assert.Equal(new BigInteger(0),Assert.Single(report.Nodes,n=>n.Node==target).Totals.Energy.Available);
            Assert.Equal(report.Totals.Energy.Received,report.Provinces.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.Totals.Energy.Received));
            Assert.Equal(report.Totals.Energy.Available,report.Provinces.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.Totals.Energy.Available));
            Assert.Equal(report.Totals.RevenueScaled,report.Provinces.Aggregate(BigInteger.Zero,(sum,p)=>sum+p.Totals.RevenueScaled));
            Assert.Equal(edge,Assert.Single(report.Lines).Edge);
            Assert.Equal(grid.Balance.Lines[0].UsedMicro,report.Lines[0].UsedMicro);
            var foreignReport=Assert.IsType<SuefPlayerElectricalReport>(moved.ReadPlayer(foreign.Owner).Snapshot.ElectricalReport);
            Assert.Empty(foreignReport.Lines);
            Assert.Equal(BigInteger.Zero,foreignReport.Totals.Energy.Available);
            Assert.Equal(BigInteger.Zero,foreignReport.Totals.RevenueScaled);
            Assert.All(foreignReport.Nodes,n=>Assert.Equal(foreign.TacticalTileId!.Value,n.Node));
            var redacted=SuefPlayerElectricalReport.Project(grid,config.Human,moved.State.Revision,
                new HashSet<PhysicalTacticalTileId>{target},moved.ProvincePresence!.ProvinceOf);
            Assert.Equal(report.Totals,redacted.Totals);
            Assert.Equal(target,Assert.Single(redacted.Nodes).Node);
            Assert.Equal(BigInteger.Zero,Assert.Single(redacted.Provinces).Totals.Energy.Available);
            Console.WriteLine($"GA_ENERGY13 nodes={report.Nodes.Count} provinces={report.Provinces.Count} lines={report.Lines.Count} owner_scope=true");
            Console.WriteLine($"GA_ENERGY12 injected={grid.Balance.InjectedMicro} delivered={grid.Balance.DeliveredMicro} loss={grid.Balance.LossMicro} exact_finance=true");
            if(productivity)VerifyProductivity(moved,provider,config.Human,true);
            next=moved;
        }
        if(fuel||cooling)
        {
            var plants=new[]{new SuefElectricalFundingOrder(config.Human,target,null,FoundationGeneratorFamily.Thermal,1UL),
                new SuefElectricalFundingOrder(config.Human,target,null,FoundationGeneratorFamily.Nuclear,1UL)};
            var thermal=next.Advance(none,electricalFunding:plants,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,2UL,null)});
            Assert.Empty(thermal.Close.Physical.ElectricalFuelDemand);
            Assert.Empty(FuelShares(thermal));
            Assert.DoesNotContain(thermal.Close.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target);
            var both=thermal.Advance(none,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,3UL,null)});
            ulong cooled=1000UL;
            if(cooling)
            {
                var cell=world.Topology.Cells[checked((int)target.FineStrategicCellId.Value-1)];
                bool water=cell.AdjacentCellIds.Any(n=>world.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater);
                long flow=world.Soil[checked((int)cell.Id.Value-1)].IncidentFlowRaw;
                long reference=SuefRetentionIntegratedCandidate.ScaleCutoff(SuefEffectiveSoilMoisture.ReferenceFlowRaw,23_042,world.Topology.Cells.Count);
                uint expected=water?1_000_000U:500_000U+(uint)((BigInteger)500_000U*flow/((BigInteger)flow+reference));
                Assert.Equal(expected,provider.ElectricalCooling!.Factor(target));
                cooled=1000UL*expected/1_000_000UL;
                Console.WriteLine($"GA_ENERGY16 water={water} flow={flow} factor={expected} cooled={cooled}");
            }
            if(fuel)Assert.Equal(2UL,Assert.Single(FuelShares(both)).Asset.FuelGeneratorId);
            else Assert.Empty(FuelShares(both));
            Assert.Equal(fuel?0UL:cooled,Assert.Single(both.Close.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target).Supply.AvailableMicro);
            next=both.Advance(none);
            if(fuel)
            {
                VerifyFuel(both,next,target,config.Human,cooled);
                Assert.Equal(2,FuelShares(next).Length);
                var operated=next.Advance(none);
                VerifyFuel(next,operated,target,config.Human,cooled);
                next=operated;
            }
            else
            {
                Assert.Empty(FuelShares(next));
                Assert.Equal(2UL*cooled,Assert.Single(next.Close.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==target).Supply.AvailableMicro);
            }
        }
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,next);
        stream.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(stream,genesis,clock,provider,rules.Settlement,cycle);
        Assert.Equal(next.Hash,restored.Hash);
        if(operation)
        {
            var expected=next.ReadPlayer(config.Human).Snapshot.ElectricalReport!;
            var actual=restored.ReadPlayer(config.Human).Snapshot.ElectricalReport!;
            Assert.Equal(expected.Totals,actual.Totals);
            Assert.Equal(expected.Nodes.ToArray(),actual.Nodes.ToArray());
            Assert.Equal(expected.Provinces.ToArray(),actual.Provinces.ToArray());
            Assert.Equal(expected.Lines.ToArray(),actual.Lines.ToArray());
        }
        Assert.Equal(next.State.Treasury.SuefElectricalProjects.ToArray(),restored.State.Treasury.SuefElectricalProjects.ToArray());
        Assert.Equal(0UL,genesis.Current.Revision);
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,disabled,rules.Settlement,cycle));
        stream.Position=0;
        var otherMode=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:!operation);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,otherMode,rules.Settlement,cycle));
        if(productivity)
        {
            stream.Position=0;
            var withoutBonus=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
                electricalConstruction:electrical,electricalOperation:true);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,withoutBonus,rules.Settlement,cycle));
        }
        if(fuel)
        {
            stream.Position=0;
            var withoutFuel=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
                electricalConstruction:electrical,electricalOperation:true,electricalProductivityBonusMicro:500_000U);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,withoutFuel,rules.Settlement,cycle));
            Assert.Equal(FuelShares(next),FuelShares(restored));
        }
        if(cooling)
        {
            stream.Position=0;
            var withoutCooling=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
                electricalConstruction:electrical,electricalOperation:true,electricalProductivityBonusMicro:500_000U,
                electricalFuel:fuel?fuelPolicy:null);
            Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,withoutCooling,rules.Settlement,cycle));
        }
        Console.WriteLine($"GA_ENERGY11 revision={next.State.Revision} projects={next.State.Treasury.SuefElectricalProjects.Count} work=500000 replay=true debit_once=true");
    }

    [Fact]
    public void OpeningElectricalCapitalUsesActualMaintenanceAndDeratesNextGridWithoutAnotherDebit()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var genesis=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,8UL)),
            new FoundationElectricalLineReference(1UL,1000UL,8UL,950_000U),1000UL,4,128L,true);
        var item=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium);
        // Deliberate scarce maintenance input and tiny capital for testing
        // loss carry; not a gameplay material or inertia recommendation.
        var upkeep=new SuefElectricalMaintenancePolicy(item,1_000_000UL,new(1UL,2UL));
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true,electricalMaintenance:upkeep);
        var none=Array.Empty<SuefFounderStep>();
        var cycle=rules.Cycle with {ExactCivilianMarket=true};
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,rules.Time,provider,rules.Settlement,cycle);
        var worker=first.State.Workers.Workers.Single(w=>w.Owner==config.Human);
        var node=worker.TacticalTileId!.Value;
        var edge=first.Fork().KnownLand(config.Human).Crossings.Where(c=>c.A==node||c.B==node)
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First().Edge;
        var built=first.Advance(none,electricalFunding:new SuefElectricalFundingOrder[]{
            new(config.Human,node,null,FoundationGeneratorFamily.Solar,4UL),new(config.Human,null,edge,null,4UL)},
            electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,1UL,null)});
        Assert.Empty(built.Close.Physical.ElectricalMaintenanceDemand);
        Assert.Empty(built.Close.Electrical!.Close.Balance.Supply);
        Assert.All(built.State.Treasury.SuefElectricalProjects,p=>Assert.Equal(0UL,p.LostMoneyMicro));
        var current=built.Advance(none,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,null,edge)});
        Assert.Single(current.Close.Physical.ElectricalMaintenanceDemand);
        Assert.Equal(0UL,current.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==0UL).LostMoneyMicro);
        VerifyElectricalMaintenance(built,current,world,upkeep);
        var nominal=4000UL*(ulong)world.NaturalEnergy.At(node).SolarMicro/1_000_000UL;
        bool observedLoss=false,observedCarry=false;
        for(int i=0;i<5;i++)
        {
            var before=current;
            current=before.Advance(none);
            VerifyElectricalMaintenance(before,current,world,upkeep);
            var plant=before.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==1UL);
            var line=before.State.Treasury.SuefElectricalProjects.Single(p=>p.GeneratorId==0UL);
            var grid=current.Close.Electrical!.Close.Balance;
            Assert.Equal(nominal*plant.SurvivingMoneyMicro/4UL,Assert.Single(grid.Supply).Supply.AvailableMicro);
            if(line.SurvivingMoneyMicro==0UL)Assert.Empty(grid.Lines);
            else Assert.Equal(1000UL*line.SurvivingMoneyMicro,Assert.Single(grid.Lines).Line.CapacityMicroPerTurn);
            observedLoss|=current.State.Treasury.SuefElectricalProjects.Any(p=>p.LostMoneyMicro>0UL);
            observedCarry|=current.State.Treasury.SuefElectricalProjects.Any(p=>!p.LossResidual.IsZero);
        }
        Assert.True(observedLoss);Assert.True(observedCarry);
        Assert.All(current.ReadPlayer(config.Human).Snapshot.OwnElectricalProjects,p=>
            Assert.Equal(current.State.Treasury.SuefElectricalProjects.Single(q=>q.Key==(p.GeneratorId,p.Edge)).SurvivingMoneyMicro,p.SurvivingMoneyMicro));
        Assert.Equal(built.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled,
            current.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,current);stream.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,provider,rules.Settlement,cycle);
        Assert.Equal(current.Hash,restored.Hash);
        Assert.Equal(current.State.Treasury.SuefElectricalProjects.ToArray(),restored.State.Treasury.SuefElectricalProjects.ToArray());
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,disabled,rules.Settlement,cycle));
        Console.WriteLine($"GA_ENERGY17 cycle={current.State.Revision} surviving={current.State.Treasury.SuefElectricalProjects.Sum(p=>(long)p.SurvivingMoneyMicro)} loss=true carry=true replay=true");
    }

    private static void VerifyElectricalMaintenance(SuefRecomposedFirstPublication opening,SuefRecomposedFirstPublication accepted,
        SuefPreparedFaultWorld world,SuefElectricalMaintenancePolicy policy)
    {
        var claims=policy.Project(opening.State.Treasury,world.Topology);
        Assert.Equal(claims,accepted.Close.Physical.ElectricalMaintenanceDemand.ToArray());
        var shares=accepted.Maintenance!.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.ElectricalCapital.HasValue).ToArray();
        Assert.Equal(claims.Length,shares.Length);
        foreach(var a in claims)
        {
            var s=Assert.Single(shares,s=>s.Asset==a);
            Assert.Equal((BigInteger)a.DemandMicro*s.Denominator,s.MaintainedNumerator+s.UnmetNumerator);
        }
        Assert.Equal(policy.Close(opening.State.Treasury,accepted.Close.Physical.Ending.Treasury,accepted.Maintenance),
            accepted.State.Treasury.SuefElectricalProjects.ToArray());
        foreach(var f in accepted.Sustainability!.Finances)
        {
            var cargo=accepted.Maintenance.Buckets.Where(b=>b.Owner==f.Owner).Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            var grid=accepted.Close.Electrical!.Close.Finances.Single(q=>q.Owner==f.Owner).BurdenScaled;
            Assert.Equal(cargo+grid,f.BurdenScaled);
            Assert.Equal(f.BurdenScaled,accepted.State.Treasury.Get(f.Owner).TotalSuefMaintenanceDebitsScaled-
                opening.State.Treasury.Get(f.Owner).TotalSuefMaintenanceDebitsScaled);
        }
    }

    private static SuefElectricalFuelPolicy FuelPolicy()=>new(new[]{
        new SuefElectricalFuelReference(FoundationGeneratorFamily.Thermal,
            FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Coal),1_000_000UL),
        new SuefElectricalFuelReference(FoundationGeneratorFamily.Nuclear,
            FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.Uranium),1_000_000UL)});

    private static SuefRealizedMaintenance.Share[] FuelShares(SuefRecomposedFirstPublication accepted)
        =>accepted.Maintenance!.Buckets.SelectMany(b=>b.Shares).Where(s=>s.Asset.FuelGeneratorId.HasValue)
            .OrderBy(s=>s.Asset.FuelGeneratorId).ToArray();

    private static void VerifyFuel(SuefRecomposedFirstPublication opening,SuefRecomposedFirstPublication accepted,
        PhysicalTacticalTileId node,CivilizationId owner,ulong cooled)
    {
        var shares=FuelShares(opening);
        var actual=Assert.Single(accepted.Close.Electrical!.Close.Balance.Supply,s=>s.Supply.Site.Node==node&&s.Supply.Site.Owner==owner);
        // Derive generation independently from preceding exact receipts,
        // not the just-procured quantities or the nominal plant rating.
        var expected=shares.Aggregate(BigInteger.Zero,(sum,s)=>sum+
            cooled*s.MaintainedNumerator/((BigInteger)s.Denominator*s.Asset.DemandMicro));
        Assert.Equal(expected,new BigInteger(actual.Supply.AvailableMicro));
        var current=FuelShares(accepted);
        Assert.Equal(2,current.Length);
        Assert.All(current,s=>Assert.Equal(1000UL,s.Asset.DemandMicro));
        foreach(var row in current)
            Assert.Equal((BigInteger)row.Asset.DemandMicro*row.Denominator,row.MaintainedNumerator+row.UnmetNumerator);
        foreach(var finance in accepted.Sustainability!.Finances)
        {
            var cargo=accepted.Maintenance!.Buckets.Where(b=>b.Owner==finance.Owner).Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled);
            var electricity=accepted.Close.Electrical.Close.Finances.Single(f=>f.Owner==finance.Owner).BurdenScaled;
            Assert.Equal(cargo+electricity,finance.BurdenScaled);
            Assert.Equal(finance.BurdenScaled,accepted.State.Treasury.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled-
                opening.State.Treasury.Get(finance.Owner).TotalSuefMaintenanceDebitsScaled);
        }
        Console.WriteLine($"GA_ENERGY15 cycle={accepted.State.Revision} fuel_claims={current.Length} available={expected} exact_finance=true");
    }

    [Fact]
    public void FuelAvailabilityUsesExactProportionalReceiptAndExpiresWithoutNewReceipt()
    {
        var physical=new GoldbergParameters(3,0);
        var node=new PhysicalTacticalTileId(physical,new StrategicCellId(1UL));
        var owner=new CivilizationId(1UL);
        var policy=FuelPolicy();
        var fleet=new FoundationGeneratorFleet(physical,Enum.GetValues<FoundationGeneratorFamily>()
            .Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,1UL)));
        fleet=fleet.Reserve(owner,node,FoundationGeneratorFamily.Thermal,1UL);
        Assert.Empty(policy.Project(fleet));
        fleet=fleet.ApplyWork(owner,1UL,1_000_000UL).Fleet.Activate(owner,1UL);
        var plant=Assert.Single(fleet.Projects);
        var claim=Assert.Single(policy.Project(fleet));
        Assert.Equal(1000UL,claim.DemandMicro);
        var worker=claim with {FuelGeneratorId=null,Worker=new PhysicalWorkerId(1UL)};
        var market=FoundationRealizedMaintenance.Evaluate(2000UL,1000UL,1_000_000UL);
        var receipt=Assert.Single(SuefRealizedMaintenance.Attribute(market,new[]{claim,worker}),s=>s.Asset.FuelGeneratorId.HasValue);
        Assert.Equal(500UL,policy.Available(plant,1000UL,receipt));
        Assert.Equal(0UL,policy.Available(plant,1000UL,null));
        Assert.Equal(1000UL,policy.Available(plant with {Family=FoundationGeneratorFamily.Solar},1000UL,null));
        Assert.Throws<InvalidOperationException>(()=>policy.Available(plant with {Id=2UL},1000UL,receipt));
    }

    [Fact]
    public void CoolingIsContinuousInRiverFlowAndAllowsDrySites()
    {
        uint F(long flow,bool water=false)=>SuefElectricalCooling.Response(500_000U,flow,8_000_000L,water);
        Assert.Equal(500_000U,F(0));
        Assert.Equal(750_000U,F(8_000_000L));
        Assert.Equal(900_000U,F(32_000_000L));
        Assert.Equal(999_999U,F(long.MaxValue));
        Assert.Equal(1_000_000U,F(0,true));
        Assert.Throws<ArgumentOutOfRangeException>(()=>F(-1));
    }

    private static void VerifyProductivity(SuefRecomposedFirstPublication accepted,SuefRecomposedCalendarProvider provider,
        CivilizationId human,bool expectBonus)
    {
        var physical=accepted.Close.Physical;
        var baseline=SuefTileProductivityProjection.Project(physical.Beginning,provider.Primary,
            physical.ProductionWorkers.ToDictionary(w=>w.Id),physical.Timeline);
        var grid=accepted.Close.Electrical!.Close.Balance;
        var actual=physical.Calendar.Production;
        Assert.Equal(baseline.Select(r=>(r.Worker,r.Owner,r.Node,r.Commodity,r.EffortMicro)).ToArray(),
            actual.Select(r=>(r.Worker,r.Owner,r.Node,r.Commodity,r.EffortMicro)).ToArray());
        var delivered=grid.Demand.ToDictionary(r=>r.Demand.Site);
        BigInteger bonus=0;
        foreach(var group in baseline.GroupBy(r=>(r.Owner,r.Node,r.Commodity)))
        {
            var before=group.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro);
            var receipt=delivered.GetValueOrDefault(new(group.Key.Owner,group.Key.Node));
            var extra=receipt is null||receipt.DeliveredMicro==0UL?BigInteger.Zero:
                before*receipt.DeliveredMicro*500_000UL/((BigInteger)receipt.Demand.RequestedMicro*1_000_000UL);
            var after=actual.Where(r=>r.Owner==group.Key.Owner&&r.Node==group.Key.Node&&r.Commodity==group.Key.Commodity)
                .Aggregate(BigInteger.Zero,(sum,r)=>sum+r.ProducedMicro);
            Assert.Equal(before+extra,after);
            if(group.Key.Owner==human)bonus+=extra;
            else Assert.Equal(BigInteger.Zero,extra);
        }
        Assert.Equal(expectBonus,bonus>0);
        Assert.Equal(physical.Calendar.TotalProductionMicro,physical.Market.TotalActiveCapacityMicroPerTurn);
        Console.WriteLine($"GA_ENERGY14 cycle={accepted.State.Revision} added_micro={bonus} same_turn=true exact_supply=true");
    }
}
