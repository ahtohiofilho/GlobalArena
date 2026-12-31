using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryNeedCausalityTests
{
    [Fact]
    public void CandidateCatalogueClassifiesAllNeedsWithoutChangingAmounts()
    {
        var definitions=SuefMilitaryCandidateCatalogue.Create().Definitions;
        var needs=definitions.SelectMany(d=>d.Needs).ToArray();
        Assert.Equal(60,needs.Count(n=>n.CausalUse==SuefMilitaryNeedUse.HumanNutrition));
        Assert.Equal(6,needs.Count(n=>n.CausalUse==SuefMilitaryNeedUse.OperationalInput));
        Assert.Equal(11,needs.Count(n=>n.CausalUse==SuefMilitaryNeedUse.PhysicalMaintenance));
        Assert.Equal(77,needs.Length);
        Assert.All(definitions,d=>Assert.Equal(6,d.Needs.Count(n=>n.CausalUse==SuefMilitaryNeedUse.HumanNutrition)));
        var petroleum=FoundationMineralCommodityCatalog.CommodityFor(FoundationMineralId.PetroleumGas);
        Assert.All(needs.Where(n=>n.CausalUse==SuefMilitaryNeedUse.OperationalInput),n=>Assert.Equal(petroleum,n.Item));
        Assert.All(needs,n=>Assert.Equal(1UL,n.LossWeight));
    }

    [Fact]
    public void PartitionPreservesEachActualRatioAndRejectsMissingOrDuplicateEvidence()
    {
        var type=SuefMilitaryCandidateCatalogue.Create().Definitions.Single(d=>d.Id==(uint)SuefMilitaryCandidateType.Mechanized);
        var owner=new CivilizationId(1UL);
        var unit=new MilitaryUnitId(1UL);
        var asset=new SuefSustainabilityPressure.AssetKey(owner,null,null,null,null,MilitaryUnit:unit);
        var rows=type.Needs.Select(n=>new SuefSustainabilityPressure.Material(asset,n.Item,n.PerTurnMicro,
            n.CausalUse==SuefMilitaryNeedUse.OperationalInput?0:1,
            n.CausalUse==SuefMilitaryNeedUse.OperationalInput?3:2,3)).ToArray();
        var reading=SuefMilitaryNeedCausality.Partition(type,unit,owner,rows.Reverse());
        Assert.Equal(6,reading.HumanNutrition.Count);
        Assert.True(Assert.Single(reading.OperationalInputs).FulfilledNumerator.IsZero);
        Assert.Equal(1,reading.PhysicalMaintenance.Count);
        Assert.Equal(rows.OrderBy(r=>r.Item.Value).ToArray(),
            reading.HumanNutrition.Concat(reading.OperationalInputs).Concat(reading.PhysicalMaintenance).OrderBy(r=>r.Item.Value).ToArray());
        Assert.Throws<ArgumentException>(()=>SuefMilitaryNeedCausality.Partition(type,unit,owner,rows.Skip(1)));
        Assert.Throws<ArgumentException>(()=>SuefMilitaryNeedCausality.Partition(type,unit,owner,rows.Skip(1).Append(rows[1])));
        Assert.Throws<ArgumentException>(()=>SuefMilitaryNeedCausality.Partition(type,unit,owner,
            rows.Skip(1).Append(rows[0] with {FulfilledNumerator=4})));
        Assert.Throws<ArgumentException>(()=>SuefMilitaryNeedCausality.Partition(type,unit,new CivilizationId(2UL),rows));
        var legacy=type with {Needs=type.Needs.Select(n=>n with {CausalUse=SuefMilitaryNeedUse.Unclassified}).ToArray()};
        Assert.Throws<ArgumentException>(()=>SuefMilitaryNeedCausality.Partition(legacy,unit,owner,rows));
    }
}
