using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefEconomyAssetProjectionTests
{
    [Fact]
    public void SharedReadProjectsOnlyCurrentOwnerAndPreservesPhysicalIdentitiesAndProgress()
    {
        var own=new CivilizationId(1UL);
        var other=new CivilizationId(2UL);
        var topology=new GoldbergParameters(2,0);
        var node=new PhysicalTacticalTileId(topology,new StrategicCellId(1UL));
        var edge=new PhysicalTacticalEdgeId(topology,new StrategicEdgeId(1UL));
        var opening=CivilizationTreasuryRuntimeState.CreateOpening(new[]{(own,0UL),(other,0UL)})
            .CloseVerifiedSuefFirstCycle("test",new Dictionary<CivilizationId,BigInteger>{
                {own,GlobalArenaMoneyScale.FromMoneyMicro(100UL)},
                {other,GlobalArenaMoneyScale.FromMoneyMicro(100UL)}});
        Assert.Empty(SuefPlayerSession.ReadOwnElectricalProjects(opening,own));
        Assert.Empty(SuefPlayerSession.ReadOwnIndustrialProjects(opening,own));

        var hydro=new SuefElectricalCapitalProject(own,1UL,node,edge,3U,5UL,10UL,10UL,true);
        var line=new SuefElectricalCapitalProject(own,0UL,null,edge,0U,7UL,12UL,4UL,false);
        var foreign=hydro with {Owner=other,GeneratorId=2UL,Edge=null,Family=4U};
        var electrical=opening.ApplyVerifiedSuefElectricalProjects(new[]{hydro,line,foreign});
        var factories=SuefIndustrialFamilies.Military.Select((family,i)=>
            new SuefIndustrialCapitalProject(own,(ulong)i+1UL,node,family,10UL,10UL,i==0?10UL:2UL,i==0)).ToArray();
        var foreignFactory=factories[0] with {Owner=other,Id=5UL};
        var accepted=electrical.ApplyVerifiedSuefIndustrialProjects(factories.Append(foreignFactory).ToArray());

        var accounts=accepted.Accounts.ToArray();
        var energy=SuefPlayerSession.ReadOwnElectricalProjects(accepted,own);
        Assert.Equal(2,energy.Count);
        Assert.Equal(new SuefPlayerElectricalProject(1UL,node,edge,3U,5UL,10UL,10UL,true),
            Assert.Single(energy.Where(p=>p.GeneratorId==1UL)));
        Assert.Equal(new SuefPlayerElectricalProject(0UL,null,edge,0U,7UL,12UL,4UL,false),
            Assert.Single(energy.Where(p=>p.GeneratorId==0UL)));
        Assert.Equal(2UL,Assert.Single(SuefPlayerSession.ReadOwnElectricalProjects(accepted,other)).GeneratorId);

        var industry=SuefPlayerSession.ReadOwnIndustrialProjects(accepted,own);
        Assert.Equal(4,industry.Count);
        foreach(var factory in factories)
            Assert.Equal(new SuefPlayerIndustrialProject(factory.Id,node,factory.Family,
                factory.SurvivingMoneyMicro,factory.Activated),Assert.Single(industry.Where(p=>p.Id==factory.Id)));
        Assert.Equal(5UL,Assert.Single(SuefPlayerSession.ReadOwnIndustrialProjects(accepted,other)).Id);
        Assert.Equal(accounts,accepted.Accounts.ToArray());
        Assert.Equal(3,accepted.SuefElectricalProjects.Count);
        Assert.Equal(5,accepted.SuefIndustrialProjects.Count);
    }
}
