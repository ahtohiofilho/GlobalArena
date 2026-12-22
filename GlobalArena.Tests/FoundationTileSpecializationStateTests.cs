using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationTileSpecializationStateTests
{
    private const ulong U=1_000_000UL;
    private static readonly GoldbergParameters G=new(48,0);
    private static readonly PhysicalTacticalTileId A=new(G,new StrategicCellId(1)),
        B=new(G,new StrategicCellId(2));
    private static readonly CivilizationId Own=new(1UL),Other=new(2UL);
    private static readonly FoundationTileSpecializationChange[] None=Array.Empty<FoundationTileSpecializationChange>();
    private static readonly FoundationTerritorialProductiveUse[] Idle=Array.Empty<FoundationTerritorialProductiveUse>();
    private static CommodityId Item(uint i)=>new(i);
    private static FoundationTileSpecializationState Empty()=>new(G,Array.Empty<FoundationTileSpecialization>());
    private static FoundationTerritorialProductiveUse Use(ulong id,PhysicalTacticalTileId node,uint item,
        PhysicalWorkerOccupation role=PhysicalWorkerOccupation.Agriculture,ulong effort=U,CivilizationId? owner=null)
        =>new(new PhysicalWorkerId(id),owner??Own,node,role,Item(item),effort);
    private static PhysicalWorkerRuntimeRecord Worker(ulong id,PhysicalTacticalTileId node,uint item,
        PhysicalWorkerActivity activity=PhysicalWorkerActivity.Producing,
        PhysicalWorkerOccupation role=PhysicalWorkerOccupation.Agriculture)
        =>new(new(id),Own,new StrategicCellId(1),Item(item),U,activity,tacticalTileId:node,occupation:role);

    [Fact]
    public void OneCommodityPerPhysicalTileAcrossWorkersAndOwners()
    {
        var empty=Empty();
        var uses=new[]{Use(1,A,3),Use(2,A,3,owner:Other),Use(3,B,4)};
        var state=empty.Advance(None,uses);
        Assert.Empty(empty.Rows);
        Assert.Equal(2,state.Rows.Count);
        Assert.Equal(Item(3),state.Read(A)!.Item);
        Assert.Equal(Item(4),state.Read(B)!.Item);
        Assert.True(state.Rows.SequenceEqual(empty.Advance(None,uses.Reverse()).Rows));
        var conflicting=new[]{Use(1,A,3),Use(2,A,4,owner:Other)};
        Assert.Throws<InvalidOperationException>(()=>empty.Advance(None,conflicting));
        Assert.Throws<InvalidOperationException>(()=>empty.Advance(None,conflicting.Reverse()));
        Assert.Throws<InvalidOperationException>(()=>state.Advance(None,new[]{Use(4,A,1,PhysicalWorkerOccupation.Forestry)}));
        Assert.Empty(empty.Rows);
    }

    [Fact]
    public void IdleSelectionPersistsAndSwitchRequiresExplicitCurrentSelection()
    {
        var state=Empty().Advance(None,new[]{Use(1,A,3)});
        var idle=state.Advance(None,Idle).Advance(None,Idle);
        Assert.Equal(state.Read(A),idle.Read(A));
        var change=new FoundationTileSpecializationChange(A,Item(3),PhysicalWorkerOccupation.Agriculture,Item(4));
        Assert.Throws<InvalidOperationException>(()=>idle.Advance(None,new[]{Use(1,A,4)}));
        Assert.Throws<InvalidOperationException>(()=>idle.Advance(new[]{change},new[]{Use(1,A,3)}));
        var switched=idle.Advance(new[]{change},new[]{Use(1,A,4),Use(2,A,4)});
        Assert.Equal(Item(4),switched.Read(A)!.Item);
        Assert.Equal(Item(3),idle.Read(A)!.Item);
        Assert.Throws<InvalidOperationException>(()=>switched.Advance(new[]{change},Idle));
        Assert.Throws<InvalidOperationException>(()=>idle.Advance(new[]{change,change},Idle));
        var restored=new FoundationTileSpecializationState(G,switched.Rows);
        Assert.True(restored.Rows.SequenceEqual(switched.Rows));
        var selected=Empty().Advance(new[]{change with {ExpectedItem=null}},Idle);
        Assert.Equal(Item(4),selected.Read(A)!.Item);
    }

    [Fact]
    public void CapitalStaysInItsTypedPoolNotInTheCommoditySelection()
    {
        var state=Empty().Advance(None,new[]{Use(1,A,3)});
        var farm=new FoundationProductiveTarget(A,FoundationProductiveActivity.Agriculture);
        var wood=new FoundationProductiveTarget(A,FoundationProductiveActivity.Forestry);
        var gold=FoundationTerritorialProductionPolicy.Target(A,PhysicalWorkerOccupation.Mining,Item(9));
        var silver=FoundationTerritorialProductionPolicy.Target(A,PhysicalWorkerOccupation.Mining,Item(10));
        Assert.True(state.UsesCapital(farm));Assert.False(state.UsesCapital(wood));
        var crop=state.Advance(new[]{new FoundationTileSpecializationChange(A,Item(3),PhysicalWorkerOccupation.Agriculture,Item(4))},Idle);
        Assert.True(crop.UsesCapital(farm));
        var mine=crop.Advance(new[]{new FoundationTileSpecializationChange(A,Item(4),PhysicalWorkerOccupation.Mining,Item(9))},Idle);
        Assert.True(mine.UsesCapital(gold));Assert.False(mine.UsesCapital(silver));
        Assert.False(mine.UsesCapital(farm));
        var restored=mine.Advance(new[]{new FoundationTileSpecializationChange(A,Item(9),PhysicalWorkerOccupation.Agriculture,Item(3))},Idle);
        Assert.True(restored.UsesCapital(farm));Assert.False(restored.UsesCapital(gold));
        Assert.False(Empty().UsesCapital(farm));
    }

    [Fact]
    public void FoundersAndActualCalendarUseOnlyProductiveSliceLocation()
    {
        var farmer=Worker(1,A,3);
        var idle=Worker(2,B,4,PhysicalWorkerActivity.Other);
        var state=FoundationTileSpecializationState.FromFounders(G,new[]{farmer,idle});
        Assert.NotNull(state.Read(A));Assert.Null(state.Read(B));
        var rows=new FoundationPersistentWorkerSlice[]{
            new(farmer.Id,A,0U,400_000U,PhysicalWorkerActivity.Traveling,PhysicalWorkerOccupation.Agriculture,null),
            new(farmer.Id,B,400_000U,600_000U,PhysicalWorkerActivity.Producing,PhysicalWorkerOccupation.Agriculture,null),
            new(idle.Id,B,0U,100_000U,PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null){ProductiveProjectId=1UL},
            new(idle.Id,B,100_000U,400_000U,PhysicalWorkerActivity.Military,PhysicalWorkerOccupation.Unassigned,null),
            new(idle.Id,B,500_000U,500_000U,PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null)};
        var next=state.AdvanceCalendar(None,new[]{farmer,idle},rows.Reverse());
        Assert.Equal(Item(3),next.Read(B)!.Item);
        Assert.Equal(Item(3),next.Read(A)!.Item);
        Assert.Throws<ArgumentException>(()=>state.AdvanceCalendar(None,new[]{farmer,idle},rows.Skip(1)));
        var conflict=rows.ToArray();
        conflict[4]=new(idle.Id,B,500_000U,500_000U,PhysicalWorkerActivity.Producing,PhysicalWorkerOccupation.Agriculture,null);
        Assert.Throws<InvalidOperationException>(()=>state.AdvanceCalendar(None,new[]{farmer,idle},conflict));
        Assert.Throws<InvalidOperationException>(()=>FoundationTileSpecializationState.FromFounders(G,new[]{farmer,Worker(3,A,4)}));
        Assert.Null(state.Read(B));
    }

    [Fact]
    public void InvalidTopologyOccupationDuplicateAndEffortFailClosed()
    {
        var empty=Empty();
        var foreign=new PhysicalTacticalTileId(new GoldbergParameters(49,0),new StrategicCellId(1));
        Assert.Throws<ArgumentException>(()=>empty.Read(foreign));
        Assert.Throws<ArgumentException>(()=>empty.Advance(None,new[]{Use(1,foreign,3)}));
        Assert.Throws<ArgumentException>(()=>empty.Advance(None,new[]{Use(1,A,3,PhysicalWorkerOccupation.Mining)}));
        Assert.Throws<ArgumentException>(()=>empty.Advance(None,new[]{Use(1,A,3,effort:0)}));
        Assert.Throws<ArgumentException>(()=>empty.Advance(None,new[]{Use(1,A,3),Use(1,B,3)}));
        Assert.Throws<ArgumentException>(()=>empty.Advance(None,new[]{Use(1,A,3,effort:U/2),Use(1,B,3,effort:U/2,owner:Other)}));
        var row=new FoundationTileSpecialization(A,PhysicalWorkerOccupation.Agriculture,Item(3));
        Assert.Throws<ArgumentException>(()=>new FoundationTileSpecializationState(G,new[]{row,row}));
        Assert.Equal(2,empty.Advance(None,new[]{Use(1,A,3,effort:U/2),Use(1,B,4,effort:U/2)}).Rows.Count);
    }
}
