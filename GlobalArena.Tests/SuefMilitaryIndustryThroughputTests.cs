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

    [Fact]
    public void OperatingShortageRestrictsThroughputWithoutDestroyingCapital()
    {
        var stock=Capacity(100);
        var budgets=stock.SelectMany(p=>p.Value.Select(c=>(Key:(p.Key,c.Node,c.Family),Value:c.SurvivingMoneyMicro)))
            .ToDictionary(p=>p.Key,p=>p.Value);
        var key=(A,Site,SuefIndustrialFamily.Infantry);
        budgets[key]=SuefIndustrialOperatingCapacity.Scale(100,1,2);
        var limited=Assert.Single(SuefMilitaryIndustry.PlanThroughput(stock,Definitions(),new[]{Order(1)},budgets));
        Assert.Equal(new BigInteger(50),limited.Available);
        budgets[key]=SuefIndustrialOperatingCapacity.Scale(100,0,1);
        Assert.Throws<InvalidOperationException>(()=>SuefMilitaryIndustry.PlanThroughput(stock,Definitions(),new[]{Order(1)},budgets));
        Assert.Equal(new BigInteger(100),stock[A].Single(c=>c.Node==Site&&c.Family==SuefIndustrialFamily.Infantry).SurvivingMoneyMicro);
        budgets[key]=SuefIndustrialOperatingCapacity.Scale(100,1,1);
        Assert.Equal(new BigInteger(100),Assert.Single(SuefMilitaryIndustry.PlanThroughput(stock,Definitions(),new[]{Order(1)},budgets)).Available);
        // Material loss remains governed by the native root response.
        var inertia=new SuefCapitalDegradationResponse.Inertia(1,4);
        Assert.Equal(100UL,SuefCapitalDegradationResponse.Advance(100,
            SuefCapitalDegradationResponse.FromFulfillment(1,1),inertia).SurvivingCapitalMicro);
        var damaged=SuefCapitalDegradationResponse.Advance(100,
            SuefCapitalDegradationResponse.FromFulfillment(0,1),inertia);
        Assert.Equal(75UL,damaged.SurvivingCapitalMicro);
        Assert.Equal(new BigInteger(75),SuefIndustrialOperatingCapacity.Scale(damaged.SurvivingCapitalMicro,1,1));
        Console.WriteLine("GA_OPERATING_MAINTENANCE01_PASS reversible_operation=true irreversible_material_loss=true");
    }
}