using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryOperatingReceiptsTests
{
    [Fact]
    public void ExactCapacityBoundHasNoMemoryOrArtificialMinimum()
    {
        Assert.Equal(0UL,SuefOperatingInputAvailability.Limit(ulong.MaxValue,0,7,7));
        Assert.Equal(ulong.MaxValue,SuefOperatingInputAvailability.Limit(ulong.MaxValue,7,0,7));
        Assert.Equal(3UL,SuefOperatingInputAvailability.Limit(10,1,2,3));
        Assert.Equal(0UL,SuefOperatingInputAvailability.Limit(1,1,2,3));
        var huge=BigInteger.Pow(10,80);
        Assert.Equal(5UL,SuefOperatingInputAvailability.Limit(10,huge,huge,2*huge));
        Assert.Throws<InvalidOperationException>(()=>SuefOperatingInputAvailability.Limit(10,2,0,1));
        Assert.Throws<InvalidOperationException>(()=>SuefOperatingInputAvailability.Limit(10,0,0,0));
    }

    [Fact]
    public void LastLegAndUnreachableFuelConstrainOnlyTheOperationalReading()
    {
        var type=SuefMilitaryCandidateCatalogue.Create().Definitions.Single(d=>d.Id==(uint)SuefMilitaryCandidateType.Mechanized);
        var unit=new MilitaryUnitId(1UL);var owner=new CivilizationId(1UL);
        var anchor=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(1UL));
        var local=new PhysicalTacticalTileId(new GoldbergParameters(3,0),new StrategicCellId(2UL));
        var shares=type.Needs.SelectMany(n=>
        {
            var asset=new SuefRealizedMaintenance.Asset(owner,local,n.Item,null,null,null,null,n.PerTurnMicro,MilitaryUnit:unit);
            if(n.CausalUse!=SuefMilitaryNeedUse.OperationalInput)
                return new[]{new SuefRealizedMaintenance.Share(asset,1UL,n.PerTurnMicro,0,0)};
            ulong half=n.PerTurnMicro/2;
            return new[]{new SuefRealizedMaintenance.Share(asset with {Node=anchor,DemandMicro=half},1UL,half,0,0),
                new SuefRealizedMaintenance.Share(asset with {DemandMicro=n.PerTurnMicro-half},1UL,0,n.PerTurnMicro-half,0)};
        }).ToArray();
        var access=new Dictionary<MilitaryUnitId,SuefMilitarySupplyPolicy.Delivery>{{unit,new(anchor,500_000U)}};
        var received=SuefSustainabilityPressure.ReadMaterials(shares,access);
        var partial=SuefMilitaryOperatingReceipts.Read(1,type,unit,owner,true,received);
        Assert.Equal(250_000UL,Assert.Single(partial.Inputs).Limit(1_000_000UL));
        access[unit]=new(anchor,0U);
        var blocked=SuefMilitaryOperatingReceipts.Read(2,type,unit,owner,true,SuefSustainabilityPressure.ReadMaterials(shares,access));
        Assert.Equal(0UL,Assert.Single(blocked.Inputs).Limit(1_000_000UL));
        var acquired=SuefMilitaryOperatingReceipts.Read(1,type,unit,owner,false,Array.Empty<SuefSustainabilityPressure.Material>());
        Assert.False(acquired.HadOpeningClaim);
        Assert.Equal(0UL,Assert.Single(acquired.Inputs).Limit(1_000_000UL));
        Assert.Throws<ArgumentException>(()=>SuefMilitaryOperatingReceipts.Read(1,type,unit,owner,true,Array.Empty<SuefSustainabilityPressure.Material>()));
        var infantry=SuefMilitaryCandidateCatalogue.Create().Definitions.Single(d=>d.Id==(uint)SuefMilitaryCandidateType.Infantry);
        Assert.Empty(SuefMilitaryOperatingReceipts.Read(1,infantry,unit,owner,false,Array.Empty<SuefSustainabilityPressure.Material>()).Inputs);
    }
}
