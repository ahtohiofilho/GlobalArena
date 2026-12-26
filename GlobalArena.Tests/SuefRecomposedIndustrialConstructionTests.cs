using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedIndustrialConstructionTests
{
    [Fact]
    public void FourMilitaryFamiliesUseAcceptedCapitalWorkerTimeAndReplayWithoutUnits()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {Regional=new GoldbergParameters(12,0)},SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var electrical=new SuefElectricalPolicy(world.Topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,950_000U),1000UL,4,128L,true);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true,industrialConstructionRate:2UL);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var original=founders.Workers.Single(w=>w.Owner==config.Human);
        var occupied=founders.Workers.Where(w=>w.Owner!=config.Human).Select(w=>w.TacticalTileId!.Value.FineStrategicCellId).ToHashSet();
        // Deliberate trusted test opening on actual ocean-facing land;
        // not a new founder policy or a grant of money, knowledge or capital.
        var coast=world.Topology.Cells.Where(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land&&!occupied.Contains(c.Id))
            .Where(c=>c.IncidentEdgeIds.Any(id=>provider.Logistics.HasFinanceableEdge(new(world.Topology.Parameters,id))&&
                world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Any(n=>
                    world.Geography.Ocean.Contains(n)&&world.SurfaceAt(n)==FoundationFineSurfaceKind.OpenWater)))
            .Select(c=>{
                var tile=new PhysicalTacticalTileId(world.Topology.Parameters,c.Id);
                var best=provider.Primary.Crops.Values.Select(item=>(Item:item,
                    Output:provider.Primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput))
                    .OrderByDescending(q=>q.Output).ThenBy(q=>q.Item.Value).First();
                return (Tile:tile,best.Item,best.Output);
            }).OrderByDescending(c=>c.Output).ThenBy(c=>c.Tile.FineStrategicCellId.Value).First();
        Assert.True(coast.Output>0UL);
        var province=donor.Boards.First(b=>b.Value.Contains(coast.Tile.FineStrategicCellId)).Key;
        var worker=new PhysicalWorkerRuntimeRecord(original.Id,original.Owner,province,coast.Item,coast.Output,
            PhysicalWorkerActivity.Producing,1_000_000U,coast.Tile,PhysicalWorkerOccupation.Agriculture,coast.Tile);
        var genesis=WorldState.SuefGenesisExploration.CreateRecomposed(world,config.Roster,
            new PhysicalWorkerRuntimeState(founders.Workers.Select(w=>w.Owner==config.Human?worker:w),true,true),rules.Nutrition);
        var none=Array.Empty<SuefFounderStep>();
        var cycle=rules.Cycle with {ExactCivilianMarket=true};
        var first=SuefRecomposedFirstPublication.Publish(genesis,none,rules.Time,provider,rules.Settlement,cycle);
        var host=new SuefRecomposedCivilianHost(first,config.Human,new(Array.Empty<SuefRecomposedDiscoveryRequest>(),4));
        var player=new SuefRecomposedPlayerSession(host);
        var foreign=first.State.Workers.Workers.First(w=>w.Owner!=config.Human);
        var families=SuefIndustrialFamilies.Military.ToArray();
        var funding=families.Select((f,i)=>new SuefIndustrialFundingOrder(config.Human,coast.Tile,f,i==0?3UL:1UL)).ToArray();
        var work=new SuefIndustrialWorkOrder(worker.Id,1UL);
        Assert.All(families,f=>Assert.True(SuefMilitaryIndustry.IsRecomposedSite(first.Fork(),provider,config.Human,coast.Tile,f)));
        Assert.True(first.State.Treasury.Get(config.Human).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(6UL));
        Assert.Empty(player.MilitaryIndustryCapacity());
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:new[]{funding[0] with {Owner=foreign.Owner}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work with {Worker=foreign.Id}}));
        Assert.Throws<ArgumentException>(()=>player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work,work}));
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,none,industrialFunding:new[]{funding[0] with {Family=SuefIndustrialFamily.Metallurgy}}));
        Assert.Same(first,host.Current);
        var view=player.Submit(first.Hash,none,industrialFunding:funding,industrialWork:new[]{work});
        var pending=host.Current;
        Assert.Equal(4,view.Snapshot.OwnIndustrialProjects.Count);
        Assert.All(pending.State.Treasury.SuefIndustrialProjects,p=>Assert.False(p.Activated));
        Assert.Empty(player.MilitaryIndustryCapacity());
        var project=Assert.Single(pending.State.Treasury.SuefIndustrialProjects,p=>p.Id==1UL);
        Assert.Equal(1_500_000UL,project.RequiredWorkMicro);
        Assert.Equal(1_000_000UL,project.CompletedWorkMicro);
        var slice=Assert.Single(pending.Close.Physical.Timeline,s=>s.Worker==worker.Id);
        Assert.Equal(1UL,slice.IndustrialProjectId);Assert.Equal(1_000_000U,slice.DurationMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(6UL),
            pending.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled-
            first.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        Assert.Throws<InvalidOperationException>(()=>player.Submit(first.Hash,none,industrialWork:new[]{work}));
        for(ulong id=1;id<=4;id++)
            player.Submit(host.Current.Hash,none,industrialWork:new[]{new SuefIndustrialWorkOrder(worker.Id,id)});
        var built=host.Current;
        Assert.All(built.State.Treasury.SuefIndustrialProjects,p=>Assert.True(p.Activated));
        Assert.Equal(families,player.MilitaryIndustryCapacity().Select(c=>c.Family).ToArray());
        Assert.Equal(new BigInteger(6),player.MilitaryIndustryCapacity().Aggregate(BigInteger.Zero,(sum,c)=>sum+c.SurvivingMoneyMicro));
        Assert.Empty(built.ReadPlayer(foreign.Owner).Snapshot.OwnIndustrialProjects);
        Assert.Empty(built.State.Warfare.Units);
        Assert.Equal(pending.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled,
            built.State.Treasury.Get(config.Human).TotalInfrastructureInvestmentScaled);
        using var stream=new MemoryStream();
        SuefExactCivilianReplayArchive.Write(stream,built);stream.Position=0;
        var replay=SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,provider,rules.Settlement,cycle);
        Assert.Equal(built.Hash,replay.Hash);
        Assert.Equal(built.State.Treasury.SuefIndustrialProjects.ToArray(),replay.State.Treasury.SuefIndustrialProjects.ToArray());
        Assert.Equal(0UL,genesis.Current.Revision);
        stream.Position=0;
        var disabled=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true,
            electricalConstruction:electrical,electricalOperation:true);
        Assert.Throws<InvalidDataException>(()=>SuefExactCivilianReplayArchive.Read(stream,genesis,rules.Time,disabled,rules.Settlement,cycle));
        Console.WriteLine($"GA_INDUSTRY06 families={families.Length} projects={built.State.Treasury.SuefIndustrialProjects.Count} units={built.State.Warfare.Units.Count} replay=true");
    }
}
