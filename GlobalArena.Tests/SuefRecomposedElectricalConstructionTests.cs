using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedElectricalConstructionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualAcceptedConstructionUsesOwnCashAndWorkerTimeAndReplays(bool operation)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World,SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var genesis=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        // Explicit small test sizes, not new economic balance constants.
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,950_000U),1000UL,4,128L,true);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:operation);
        // Fast explicit test clock for the later real remote-worker arrival;
        // no change to the normal game travel policy.
        var clock=operation?rules.Time with {EffortUnitsPerTurn=uint.MaxValue}:rules.Time;
        var cycle=rules.Cycle with {ExactCivilianMarket=true};
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,clock,provider,rules.Settlement,cycle);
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
        var finished=player.Submit(built.Hash,none,electricalWork:new[]{new SuefElectricalWorkOrder(worker.Id,null,edge)});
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
            Assert.Equal(500UL,Assert.Single(lineCommissioning.Close.Receipts,
                row=>row.Demand.Demand.Site.Owner==config.Human).Demand.Demand.RequestedMicro);
        }
        var next=host.Current.Advance(none);
        Assert.Equal(host.Current.State.Treasury.SuefElectricalProjects.ToArray(),next.State.Treasury.SuefElectricalProjects.ToArray());
        if(operation)
        {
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
            Console.WriteLine($"GA_ENERGY12 injected={grid.Balance.InjectedMicro} delivered={grid.Balance.DeliveredMicro} loss={grid.Balance.LossMicro} exact_finance=true");
            next=moved;
        }
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,next);
        stream.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(stream,genesis,clock,provider,rules.Settlement,cycle);
        Assert.Equal(next.Hash,restored.Hash);
        Assert.Equal(next.State.Treasury.SuefElectricalProjects.ToArray(),restored.State.Treasury.SuefElectricalProjects.ToArray());
        Assert.Equal(0UL,genesis.Current.Revision);
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,disabled,rules.Settlement,cycle));
        stream.Position=0;
        var otherMode=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:!operation);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,clock,otherMode,rules.Settlement,cycle));
        Console.WriteLine($"GA_ENERGY11 revision={next.State.Revision} projects={next.State.Treasury.SuefElectricalProjects.Count} work=500000 replay=true debit_once=true");
    }
}
