using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryIndustryThroughputTests
{
    private static PhysicalTacticalTileId Tile(ulong id)=>new(new GoldbergParameters(3,0),new StrategicCellId(id));
    private static readonly CivilizationId A=new(1UL),B=new(2UL);
    private static readonly PhysicalTacticalTileId Site=Tile(1),Other=Tile(2);

    private static IReadOnlyDictionary<uint,SuefMilitaryUnitDefinition> Definitions()
    {
        SuefMilitaryUnitDefinition Type(uint id,SuefIndustrialFamily family,ulong work)
            =>new(id,family,1UL,work,new[]{new SuefMilitaryUnitNeed(new CommodityId(3U),1UL)});
        return new[]{Type(1,SuefIndustrialFamily.Infantry,2),Type(2,SuefIndustrialFamily.Infantry,3),
            Type(3,SuefIndustrialFamily.HeavyLand,4)}.ToDictionary(d=>d.Id);
    }

    private static IReadOnlyDictionary<CivilizationId,IReadOnlyList<SuefMilitaryIndustryCapacity>> Capacity(ulong surviving)
        =>new Dictionary<CivilizationId,IReadOnlyList<SuefMilitaryIndustryCapacity>>
        {
            [A]=new[]{new SuefMilitaryIndustryCapacity(Site,SuefIndustrialFamily.Infantry,100,surviving),
                new SuefMilitaryIndustryCapacity(Site,SuefIndustrialFamily.HeavyLand,100,4),
                new SuefMilitaryIndustryCapacity(Other,SuefIndustrialFamily.Infantry,100,2)},
            [B]=new[]{new SuefMilitaryIndustryCapacity(Site,SuefIndustrialFamily.Infantry,100,2)}
        };

    private static SuefMilitaryPurchaseOrder Order(uint type,ulong province=1)
        =>new(A,Site,new StrategicCellId(province),type);

    [Fact]
    public void TypesAndProvinceLabelsShareOnePhysicalPool()
    {
        var orders=new[]{Order(1),Order(2,2)};
        var plan=SuefMilitaryIndustry.PlanThroughput(Capacity(5),Definitions(),orders);
        var row=Assert.Single(plan);
        Assert.Equal(new BigInteger(5),row.Committed);
        Assert.Equal(BigInteger.Zero,row.Remaining);
        Assert.Equal(plan.ToArray(),SuefMilitaryIndustry.PlanThroughput(Capacity(5),Definitions(),orders.Reverse().ToArray()).ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanThroughput(Capacity(4),Definitions(),orders));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanThroughput(Capacity(5),Definitions(),orders.Append(Order(1)).ToArray()));
    }

    [Fact]
    public void OwnerSiteAndFamilyAreIndependentAndOpeningBudgetRenews()
    {
        var orders=new[]{Order(1),Order(3),Order(1) with {Node=Other},Order(1) with {Owner=B}};
        var plan=SuefMilitaryIndustry.PlanThroughput(Capacity(3),Definitions(),orders);
        Assert.Equal(4,plan.Count);
        Assert.Equal(BigInteger.One,plan.Single(p=>p.Owner==A && p.Node==Site && p.Family==SuefIndustrialFamily.Infantry).Remaining);
        Assert.Equal(plan.ToArray(),SuefMilitaryIndustry.PlanThroughput(Capacity(3),Definitions(),orders).ToArray());
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanThroughput(Capacity(1),Definitions(),orders));
    }
}