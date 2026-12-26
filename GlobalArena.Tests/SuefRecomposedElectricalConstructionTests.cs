using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedElectricalConstructionTests
{
    [Fact]
    public void ActualAcceptedConstructionUsesOwnCashAndWorkerTimeAndReplays()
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
            new FoundationElectricalLineReference(1UL,1000UL,2UL,950_000U),1000UL,4,16L,true);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,electricalConstruction:electrical);
        var cycle=rules.Cycle with {ExactCivilianMarket=true};
        var none=Array.Empty<SuefFounderStep>();
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,rules.Time,provider,rules.Settlement,cycle);
        var host=new SuefRecomposedCivilianHost(first,config.Human,new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4));
        var player=new SuefRecomposedPlayerSession(host);
        var worker=first.State.Workers.Workers.Single(w=>w.Owner==config.Human);
        var foreign=first.State.Workers.Workers.First(w=>w.Owner!=config.Human);
        var node=worker.TacticalTileId!.Value;
        var edge=first.Fork().KnownLand(config.Human).Crossings.Where(c=>c.A==node||c.B==node)
            .OrderBy(c=>c.Edge.FineStrategicEdgeId.Value).First().Edge;
        Assert.True(world.NaturalEnergy.At(node).SolarMicro>0);
        Assert.True(first.State.Treasury.Get(config.Human).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(2UL));
        Assert.Empty(first.State.Treasury.SuefElectricalProjects);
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
        var next=host.Current.Advance(none);
        Assert.Equal(host.Current.State.Treasury.SuefElectricalProjects.ToArray(),next.State.Treasury.SuefElectricalProjects.ToArray());
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,next);
        stream.Position=0;
        var restored=SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,provider,rules.Settlement,cycle);
        Assert.Equal(next.Hash,restored.Hash);
        Assert.Equal(next.State.Treasury.SuefElectricalProjects.ToArray(),restored.State.Treasury.SuefElectricalProjects.ToArray());
        Assert.Equal(0UL,genesis.Current.Revision);
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,disabled,rules.Settlement,cycle));
        Console.WriteLine($"GA_ENERGY11 revision={next.State.Revision} projects={next.State.Treasury.SuefElectricalProjects.Count} work=500000 replay=true debit_once=true");
    }
}
