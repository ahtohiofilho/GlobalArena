using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileAutomationSweepTests
{
    private static SuefTileAutomationCandidate Candidate(ulong node,ulong worker,bool idle)=>
        new(new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(node)),new PhysicalWorkerId(worker),idle);

    [Fact]
    public void IdleFirstFiniteSweepUsesCurrentRepresentativeAndDrainsDespiteRefresh()
    {
        var a=Candidate(1,1,false);var b=Candidate(2,2,true);var c=Candidate(3,3,false);
        var start=SuefTileAutomationSweep.Empty.Select(new[]{c,b,a},SuefTerritorialAutomationTrigger.FirstAcceptedClose);
        Assert.Equal(b,start.Candidate);
        Assert.Equal(3,start.Sweep.RemainingCount);
        Assert.Throws<InvalidOperationException>(()=>start.Sweep.Complete(a.Node));
        var deferred=start.Sweep.Select(new[]{a,b,c},SuefTerritorialAutomationTrigger.None);
        Assert.Equal(b,deferred.Candidate);
        var next=deferred.Sweep.Complete(b.Node);
        var replacement=Candidate(1,10,true);
        var selected=next.Select(new[]{b,c,replacement},SuefTerritorialAutomationTrigger.WorkforceChanged);
        Assert.Equal(replacement,selected.Candidate);
        var tail=selected.Sweep.Complete(a.Node).Select(new[]{b,c,replacement},SuefTerritorialAutomationTrigger.IdleResident);
        Assert.Equal(c,tail.Candidate);
        var fresh=tail.Sweep.Complete(c.Node).Select(new[]{b,c,replacement},SuefTerritorialAutomationTrigger.None);
        Assert.Equal(replacement,fresh.Candidate);
        Assert.Equal(3,fresh.Sweep.RemainingCount);
        var quiet=SuefTileAutomationSweep.Empty.Select(new[]{a,b,c},SuefTerritorialAutomationTrigger.None);
        Assert.Null(quiet.Candidate);
    }
}
