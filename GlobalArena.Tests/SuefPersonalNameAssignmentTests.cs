using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefPersonalNameAssignmentTests
{
    [Fact]
    public void MatricesAreSeededPerCivilizationAndNotAnExclusiveRoster()
    {
        const ulong seed=104729UL;
        var owners=Enumerable.Range(1,128).Select(i=>new CivilizationId((ulong)i)).ToArray();
        var first=owners.ToDictionary(o=>o,o=>SuefPersonalNameAssignment.MatrixFor(seed,o));
        Assert.All(first.Values,m=>Assert.Contains(m,SuefPersonalNameCatalogue.Matrices));
        Assert.True(first.Values.Distinct().Count()>1);
        Assert.True(first.Values.Distinct().Count()<owners.Length);
        foreach(var owner in owners.Reverse())
            Assert.Equal(first[owner],SuefPersonalNameAssignment.MatrixFor(seed,owner));
        Assert.Contains(owners,o=>first[o]!=SuefPersonalNameAssignment.MatrixFor(seed+1UL,o));
        Assert.Throws<ArgumentException>(()=>SuefPersonalNameAssignment.MatrixFor(seed,default));
    }

    [Fact]
    public void WorkerNamesAreStableAcrossMovementCaptureAndNewAcquisitions()
    {
        const ulong seed=104729UL;
        var original=new CivilizationId(1UL);
        var conqueror=new CivilizationId(2UL);
        var id=new PhysicalWorkerId(7UL);
        var tile=new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(1UL));
        var next=new PhysicalTacticalTileId(new GoldbergParameters(48,0),new StrategicCellId(2UL));
        var acquired=new SuefExplorationRuntimeState.Observation(id,original,tile,0,0L,new[]{tile},new[]{tile});
        var captured=new SuefExplorationRuntimeState.Observation(id,conqueror,next,1,10L,
            new[]{tile,next},new[]{tile,next},original);
        var name=SuefPersonalNameAssignment.Worker(seed,acquired);
        Assert.Equal(name,SuefPersonalNameAssignment.Worker(seed,captured));
        Assert.Equal(name,SuefPersonalNameAssignment.Worker(seed,id,original));
        Assert.Equal(SuefPersonalNameAssignment.MatrixFor(seed,original),name.Matrix);
        var newborn=new SuefExplorationRuntimeState.Observation(new PhysicalWorkerId(8UL),
            conqueror,next,0,0L,new[]{next},new[]{next});
        Assert.Equal(SuefPersonalNameAssignment.MatrixFor(seed,conqueror),
            SuefPersonalNameAssignment.Worker(seed,newborn).Matrix);
        Assert.Equal(name,SuefPersonalNameAssignment.Worker(seed,acquired));
    }

    [Fact]
    public void CommanderAndWorkerUseSameMatrixButIndependentNamingDomains()
    {
        const ulong seed=1618033UL;
        var owner=new CivilizationId(1UL);
        var workers=Enumerable.Range(1,128).Select(i=>
            SuefPersonalNameAssignment.Worker(seed,new PhysicalWorkerId((ulong)i),owner)).ToArray();
        var commanders=Enumerable.Range(1,128).Select(i=>
            SuefPersonalNameAssignment.Commander(seed,new MilitaryUnitId((ulong)i),owner)).ToArray();
        var matrix=SuefPersonalNameAssignment.MatrixFor(seed,owner);
        Assert.All(workers.Concat(commanders),n=>{
            Assert.Equal(matrix,n.Matrix);
            Assert.False(string.IsNullOrWhiteSpace(n.DisplayName));
        });
        Assert.Contains(workers,n=>n.Form==SuefPersonalNameForm.Masculine);
        Assert.Contains(workers,n=>n.Form==SuefPersonalNameForm.Feminine);
        Assert.Contains(commanders,n=>n.Form==SuefPersonalNameForm.Masculine);
        Assert.Contains(commanders,n=>n.Form==SuefPersonalNameForm.Feminine);
        Assert.Contains(Enumerable.Range(0,workers.Length),i=>workers[i]!=commanders[i]);
        foreach(int i in Enumerable.Range(0,workers.Length).Reverse())
        {
            Assert.Equal(workers[i],SuefPersonalNameAssignment.Worker(seed,new PhysicalWorkerId((ulong)i+1UL),owner));
            Assert.Equal(commanders[i],SuefPersonalNameAssignment.Commander(seed,new MilitaryUnitId((ulong)i+1UL),owner));
        }
        Assert.Throws<ArgumentException>(()=>SuefPersonalNameAssignment.Worker(seed,default(PhysicalWorkerId),owner));
        Assert.Throws<ArgumentException>(()=>SuefPersonalNameAssignment.Commander(seed,default,owner));
    }
}
