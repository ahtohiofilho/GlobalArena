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
    public void PortugueseLineageSurvivesCaptureBirthMovementAndFurtherGenerations()
    {
        const ulong seed=104729UL;
        var owners=Enumerable.Range(1,200).Select(i=>new CivilizationId((ulong)i)).ToArray();
        var original=owners.First(o=>SuefPersonalNameAssignment.MatrixFor(seed,o)==SuefLinguisticMatrix.Portuguese);
        var conqueror=owners.First(o=>SuefPersonalNameAssignment.MatrixFor(seed,o)==SuefLinguisticMatrix.English);
        var laterOwner=owners.First(o=>SuefPersonalNameAssignment.MatrixFor(seed,o)==SuefLinguisticMatrix.French);
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(3,0));
        var tile=new PhysicalTacticalTileId(topology.Parameters,topology.Cells[0].Id);
        var target=new PhysicalTacticalTileId(topology.Parameters,topology.Cells[0].AdjacentCellIds[0]);
        PhysicalWorkerRuntimeRecord Person(ulong id,CivilizationId owner,PhysicalTacticalTileId position)
            =>new(new PhysicalWorkerId(id),owner,position.FineStrategicCellId,
                new CommodityId(1U),100UL,PhysicalWorkerActivity.Other,
                tacticalTileId:position,occupation:PhysicalWorkerOccupation.Unassigned);
        var parent=Person(1,original,tile);
        var opening=SuefExplorationRuntimeState.Create(topology,
            new PhysicalWorkerRuntimeState(new[]{parent},true,true));
        var name=SuefPersonalNameAssignment.Worker(seed,Assert.Single(opening.Observations));
        var captured=opening.AfterWorkerTransfers(new Dictionary<PhysicalWorkerId,CivilizationId>{{parent.Id,conqueror}});
        var child=Person(2,conqueror,tile);
        var born=captured.AppendNewborns(topology,new[]{child},new[]{parent.Id});
        var firstChild=born.Observations.Single(o=>o.Worker==child.Id);
        Assert.Equal(conqueror,firstChild.Owner);
        Assert.Equal(conqueror,firstChild.AcquisitionOwner);
        Assert.Equal(original,firstChild.LinguisticOriginOwner);
        Assert.Equal(name,SuefPersonalNameAssignment.Worker(seed,born.Observations.Single(o=>o.Worker==parent.Id)));
        var childName=SuefPersonalNameAssignment.Worker(seed,firstChild);
        Assert.Equal(SuefLinguisticMatrix.Portuguese,childName.Matrix);
        Assert.Equal(SuefPersonalNameAssignment.Worker(seed,child.Id,original),childName);
        var moved=born.AfterStep(topology,new SuefFounderStep(conqueror,child.Id,tile,target),1);
        var capturedAgain=moved.AfterWorkerTransfers(new Dictionary<PhysicalWorkerId,CivilizationId>{{child.Id,laterOwner}});
        var grandchild=Person(3,laterOwner,target);
        var next=capturedAgain.AppendNewborns(topology,new[]{grandchild},new[]{child.Id});
        var secondChild=next.Observations.Single(o=>o.Worker==grandchild.Id);
        Assert.Equal(laterOwner,secondChild.AcquisitionOwner);
        Assert.Equal(original,secondChild.LinguisticOriginOwner);
        Assert.Equal(SuefLinguisticMatrix.Portuguese,SuefPersonalNameAssignment.Worker(seed,secondChild).Matrix);
        Assert.Equal(childName,SuefPersonalNameAssignment.Worker(seed,next.Observations.Single(o=>o.Worker==child.Id)));
        Assert.Equal(SuefPersonalNameAssignment.Worker(seed,grandchild.Id,original),
            SuefPersonalNameAssignment.Worker(seed,secondChild));
        Assert.Single(opening.Observations);
        Assert.Throws<ArgumentException>(()=>captured.AppendNewborns(topology,new[]{child},Array.Empty<PhysicalWorkerId>()));
        Assert.Throws<InvalidOperationException>(()=>captured.AppendNewborns(topology,new[]{child},new[]{grandchild.Id}));
        Assert.Throws<InvalidOperationException>(()=>captured.AppendNewborns(topology,new[]{Person(4,original,tile)},new[]{parent.Id}));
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
