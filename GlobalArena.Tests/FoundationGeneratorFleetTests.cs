using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationGeneratorFleetTests
{
    private static readonly GoldbergParameters Fine=new(48,0);
    private static readonly CivilizationId Owner=new(1UL),Other=new(2UL);
    private static readonly PhysicalTacticalTileId Site=new(Fine,new StrategicCellId(1UL));
    private static FoundationGeneratorReference[] References()=>Enum.GetValues<FoundationGeneratorFamily>()
        .Select(f=>new FoundationGeneratorReference(f,1_000_000UL,2_000_000UL,1_000_000UL)).ToArray();

    [Fact]
    public void ElectricityIsTwentyFirstIdentityWithoutChangingBasalCargoDemand()
    {
        Assert.Equal(21U,FoundationElectricityCommodity.Item.Value);
        Assert.False(FoundationMineralCommodityCatalog.TryGetMineral(FoundationElectricityCommodity.Item,out _));
        var items=Enumerable.Range(1,20).Select(i=>new CommodityId((uint)i)).ToArray();
        var demand=FoundationIndependentCommodityDemand.CreateBalancedCandidate(items);
        Assert.Equal(items,demand.Commodities.ToArray());
        Assert.Throws<ArgumentException>(()=>FoundationIndependentCommodityDemand.CreateBalancedCandidate(
            items.Append(FoundationElectricityCommodity.Item)));
    }

    [Fact]
    public void AllSixFamiliesRequireFundingWorkAndCommissioning()
    {
        var empty=new FoundationGeneratorFleet(Fine,References());
        var fleet=empty;
        foreach(var family in Enum.GetValues<FoundationGeneratorFamily>())
        {
            ulong before=fleet.CapacityAt(Owner,Site);
            fleet=fleet.Reserve(Owner,Site,family,1_000_000UL);
            var p=fleet.Projects[^1];
            Assert.Equal(before,fleet.CapacityAt(Owner,Site));
            Assert.Throws<InvalidOperationException>(()=>fleet.Activate(Owner,p.Id));
            Assert.Throws<InvalidOperationException>(()=>fleet.ApplyWork(Other,p.Id,1UL));
            var partial=fleet.ApplyWork(Owner,p.Id,400_000UL);
            Assert.Equal(400_000UL,partial.UsedWorkMicro);
            Assert.Equal(0UL,partial.UnusedWorkMicro);
            Assert.Equal(0UL,fleet.Projects[^1].Progress.CompletedEffortMicro);
            var final=partial.Fleet.ApplyWork(Owner,p.Id,900_000UL);
            Assert.Equal(600_000UL,final.UsedWorkMicro);
            Assert.Equal(300_000UL,final.UnusedWorkMicro);
            Assert.Equal(before,final.Fleet.CapacityAt(Owner,Site));
            fleet=final.Fleet.Activate(Owner,p.Id);
            Assert.Equal(before+2_000_000UL,fleet.CapacityAt(Owner,Site));
            Assert.Throws<InvalidOperationException>(()=>fleet.Activate(Owner,p.Id));
            Assert.Throws<InvalidOperationException>(()=>fleet.ApplyWork(Owner,p.Id,1UL));
            Assert.Equal(0UL,fleet.CapacityAt(Other,Site));
        }
        Assert.Empty(empty.Projects);
        Assert.Equal(0UL,empty.CapacityAt(Owner,Site));
        Assert.Equal(6,fleet.Projects.Count);
        Assert.Equal(12_000_000UL,fleet.CapacityAt(Owner,Site));
    }

    [Fact]
    public void ExpansionIsSeparateFixedCapitalProject()
    {
        var fleet=new FoundationGeneratorFleet(Fine,References()).Reserve(Owner,Site,
            FoundationGeneratorFamily.Solar,1_000_000UL);
        fleet=fleet.ApplyWork(Owner,1UL,1_000_000UL).Fleet.Activate(Owner,1UL);
        var original=Assert.Single(fleet.Projects);
        var expanded=fleet.Reserve(Owner,Site,FoundationGeneratorFamily.Solar,250_000UL);
        Assert.Equal(2_000_000UL,expanded.CapacityAt(Owner,Site));
        expanded=expanded.ApplyWork(Owner,2UL,250_000UL).Fleet.Activate(Owner,2UL);
        Assert.Equal(original,expanded.Projects[0]);
        Assert.Equal(250_000UL,expanded.Projects[1].Progress.FundedMoneyMicro);
        Assert.Equal(2_500_000UL,expanded.CapacityAt(Owner,Site));
        Assert.Equal(2_000_000UL,fleet.CapacityAt(Owner,Site));
    }

    [Fact]
    public void RejectInvalidConfigurationAndOverflow()
    {
        Assert.Throws<ArgumentException>(()=>new FoundationGeneratorFleet(Fine,References().Skip(1)));
        var refs=References();refs[0]=refs[0] with {ReferenceCapitalMoneyMicro=0UL};
        Assert.Throws<ArgumentException>(()=>new FoundationGeneratorFleet(Fine,refs));
        var fleet=new FoundationGeneratorFleet(Fine,References());
        Assert.Throws<ArgumentOutOfRangeException>(()=>fleet.Reserve(Owner,Site,FoundationGeneratorFamily.Hydro,0UL));
        var foreign=new PhysicalTacticalTileId(new GoldbergParameters(96,0),new StrategicCellId(1UL));
        Assert.Throws<ArgumentException>(()=>fleet.Reserve(Owner,foreign,FoundationGeneratorFamily.Hydro,1UL));
        var oversized=fleet.Reserve(Owner,Site,FoundationGeneratorFamily.Thermal,ulong.MaxValue);
        oversized=oversized.ApplyWork(Owner,1UL,ulong.MaxValue).Fleet;
        Assert.Throws<OverflowException>(()=>oversized.Activate(Owner,1UL));
        Assert.Equal(0UL,oversized.CapacityAt(Owner,Site));
    }
}
