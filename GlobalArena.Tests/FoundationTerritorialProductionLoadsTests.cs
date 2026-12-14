using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationTerritorialProductionLoadsTests
{
    private const ulong U=1_000_000UL;
    private static readonly PhysicalTacticalTileId A=new(new GoldbergParameters(48,0),new StrategicCellId(1UL));
    private static readonly PhysicalTacticalTileId B=new(new GoldbergParameters(48,0),new StrategicCellId(2UL));
    private static readonly CivilizationId Own=new(1UL),Other=new(2UL);
    private static CommodityId Item(uint i)=>new(i);
    private static FoundationTerritorialProductiveUse Use(ulong worker,CivilizationId owner,
        PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,uint item,ulong effort=U)=>
        new(new PhysicalWorkerId(worker),owner,node,occupation,Item(item),effort);

    [Fact]
    public void SurfaceCompetitionAndCapitalPoolsAreIndependent()
    {
        var policy=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var uses=new[]{
            Use(1,Own,A,PhysicalWorkerOccupation.Agriculture,3),
            Use(2,Own,A,PhysicalWorkerOccupation.Agriculture,4,U/2),
            Use(3,Own,A,PhysicalWorkerOccupation.Forestry,1),
            Use(4,Other,A,PhysicalWorkerOccupation.Mining,2),
            Use(5,Own,A,PhysicalWorkerOccupation.Mining,9),
            Use(6,Own,A,PhysicalWorkerOccupation.Mining,10),
            Use(7,Own,B,PhysicalWorkerOccupation.Agriculture,3)};
        var loads=FoundationTerritorialProductionLoads.FromUses(policy,uses);
        var farm=loads.Read(Own,A,PhysicalWorkerOccupation.Agriculture,Item(3));
        Assert.Equal(1_500_000UL,farm.AssetEffortMicro);
        Assert.Equal((BigInteger)4*U*U,farm.PressureNumerator);
        Assert.Equal(farm,loads.Read(Own,A,PhysicalWorkerOccupation.Agriculture,Item(8)));
        Assert.Equal(0UL,loads.Read(Other,A,PhysicalWorkerOccupation.Agriculture,Item(3)).AssetEffortMicro);
        var wood=loads.Read(Own,A,PhysicalWorkerOccupation.Forestry,Item(1));
        var stone=loads.Read(Other,A,PhysicalWorkerOccupation.Mining,Item(2));
        var gold=loads.Read(Own,A,PhysicalWorkerOccupation.Mining,Item(9));
        var silver=loads.Read(Own,A,PhysicalWorkerOccupation.Mining,Item(10));
        Assert.Equal(U,wood.AssetEffortMicro);
        Assert.Equal(U,stone.AssetEffortMicro);
        Assert.Equal(0UL,loads.Read(Own,A,PhysicalWorkerOccupation.Mining,Item(2)).AssetEffortMicro);
        Assert.Equal(U,gold.AssetEffortMicro);
        Assert.Equal(U,silver.AssetEffortMicro);
        Assert.NotEqual(gold.Target,silver.Target);
        Assert.Null(stone.Target.Mineral);
        Assert.NotNull(gold.Target.Mineral);
        Assert.Equal(farm.PressureNumerator,gold.PressureNumerator);
        Assert.Equal(250_000U,gold.ExposureMicro);
        Assert.Equal((BigInteger)U*U,loads.Read(Own,B,PhysicalWorkerOccupation.Agriculture,Item(3)).PressureNumerator);
        var reversed=FoundationTerritorialProductionLoads.FromUses(policy,uses.Reverse());
        Assert.Equal(farm,reversed.Read(Own,A,PhysicalWorkerOccupation.Agriculture,Item(3)));
    }

    [Fact]
    public void ActualCalendarExcludesTravelConstructionAndIdleAndUsesSliceLocation()
    {
        var a=new PhysicalWorkerRuntimeRecord(new(1UL),Own,new StrategicCellId(1UL),Item(3),
            U,PhysicalWorkerActivity.Producing,tacticalTileId:A,occupation:PhysicalWorkerOccupation.Agriculture);
        var b=new PhysicalWorkerRuntimeRecord(new(2UL),Own,new StrategicCellId(1UL),Item(1),
            U,PhysicalWorkerActivity.Producing,tacticalTileId:A,occupation:PhysicalWorkerOccupation.Forestry);
        var rows=new FoundationPersistentWorkerSlice[]{
            new(a.Id,A,0U,400_000U,PhysicalWorkerActivity.Traveling,PhysicalWorkerOccupation.Agriculture,null),
            new(a.Id,B,400_000U,600_000U,PhysicalWorkerActivity.Producing,PhysicalWorkerOccupation.Agriculture,null),
            new(b.Id,A,0U,100_000U,PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null){ProductiveProjectId=1UL},
            new(b.Id,A,100_000U,400_000U,PhysicalWorkerActivity.Producing,PhysicalWorkerOccupation.Forestry,null),
            new(b.Id,A,500_000U,500_000U,PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null)};
        var policy=FoundationTerritorialProductionPolicy.SurfaceCandidate();
        var loads=FoundationTerritorialProductionLoads.FromCalendar(policy,new[]{a,b},rows.Reverse());
        var source=loads.Read(Own,A,PhysicalWorkerOccupation.Agriculture,Item(3));
        var target=loads.Read(Own,B,PhysicalWorkerOccupation.Agriculture,Item(3));
        Assert.Equal(0UL,source.AssetEffortMicro);
        Assert.Equal((BigInteger)400_000UL*U,source.PressureNumerator);
        Assert.Equal(600_000UL,target.AssetEffortMicro);
        Assert.Equal((BigInteger)600_000UL*U,target.PressureNumerator);
        Assert.Equal(400_000UL,loads.Read(Own,A,PhysicalWorkerOccupation.Forestry,Item(1)).AssetEffortMicro);
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialProductionLoads.FromCalendar(policy,new[]{a,b},rows.Skip(1)));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialProductionLoads.FromCalendar(policy,new[]{a,b},rows.Append(rows[0])));
    }

    [Fact]
    public void ExplicitProfilesAllowAsymmetricCompetitionAndRejectInvalidScope()
    {
        var profiles=Enumerable.Range(1,20).Select(i=>new FoundationTerritorialActivityProfile(
            Item((uint)i),i==1?0U:1_000_000U,i==1?1_000_000U:0U)).ToArray();
        var policy=new FoundationTerritorialProductionPolicy(profiles);
        var loads=FoundationTerritorialProductionLoads.FromUses(policy,new[]{
            Use(1,Own,A,PhysicalWorkerOccupation.Forestry,1),
            Use(2,Own,A,PhysicalWorkerOccupation.Agriculture,3)});
        Assert.Equal((BigInteger)U*U,loads.Read(Own,A,PhysicalWorkerOccupation.Forestry,Item(1)).PressureNumerator);
        Assert.Equal(1_000_000U,loads.Read(Own,A,PhysicalWorkerOccupation.Forestry,Item(1)).ExposureMicro);
        Assert.Equal(0U,loads.Read(Own,A,PhysicalWorkerOccupation.Agriculture,Item(3)).ExposureMicro);
        Assert.Throws<ArgumentException>(()=>new FoundationTerritorialProductionPolicy(profiles.Skip(1)));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialProductionPolicy.Target(A,PhysicalWorkerOccupation.Mining,Item(3)));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialProductionLoads.FromUses(policy,new[]{
            Use(1,Own,A,PhysicalWorkerOccupation.Forestry,1),Use(1,Own,B,PhysicalWorkerOccupation.Forestry,1)}));
        Assert.Throws<ArgumentException>(()=>FoundationTerritorialProductionLoads.FromUses(policy,new[]{
            Use(1,Own,A,PhysicalWorkerOccupation.Forestry,1,U/2),Use(1,Other,B,PhysicalWorkerOccupation.Forestry,1,U/2)}));
    }
}
