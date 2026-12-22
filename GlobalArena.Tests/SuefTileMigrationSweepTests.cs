using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileMigrationSweepTests
{
    [Fact]
    public void RefreshDoesNotJumpUnexaminedPrefixAndRemovedCandidatesDisappear()
    {
        var parameters=new GoldbergParameters(48,0);
        PhysicalTacticalTileId Node(ulong id)=>new(parameters,new StrategicCellId(id));
        SuefFounderStep Step(ulong worker,ulong target)=>new(new CivilizationId(1),new PhysicalWorkerId(worker),Node(1),Node(target));
        var a=Step(1,2);var b=Step(1,3);var c=Step(2,3);
        var first=SuefTileMigrationSweep.Empty.Select(new[]{c,b,a},SuefTerritorialAutomationTrigger.FirstAcceptedClose);
        Assert.Equal(new[]{a,b,c},first.Candidates.ToArray());
        var defer=first.Sweep.Complete(0).Select(new[]{a,b,c},SuefTerritorialAutomationTrigger.None);
        Assert.Equal(first.Candidates.ToArray(),defer.Candidates.ToArray());
        var next=defer.Sweep.Complete(1).Select(new[]{a,c},SuefTerritorialAutomationTrigger.WorkforceChanged);
        Assert.Equal(c,Assert.Single(next.Candidates));
        Assert.Throws<ArgumentOutOfRangeException>(()=>next.Sweep.Complete(2));
        var refreshed=next.Sweep.Complete(1).Select(new[]{c,a},SuefTerritorialAutomationTrigger.None);
        Assert.Equal(new[]{a,c},refreshed.Candidates.ToArray());
        Assert.Empty(SuefTileMigrationSweep.Empty.Select(new[]{a},SuefTerritorialAutomationTrigger.None).Candidates);
    }
}
