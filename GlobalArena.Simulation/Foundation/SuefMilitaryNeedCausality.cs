using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefMilitaryNeedUse
{
    Unclassified=0,
    HumanNutrition,
    OperationalInput,
    PhysicalMaintenance
}

// Read-only partition of the exact unit/item fulfillment already established
// after supply routing. No demand, debit, availability rule, damage or recovery.
internal static class SuefMilitaryNeedCausality
{
    internal sealed record Reading(
        IReadOnlyList<SuefSustainabilityPressure.Material> HumanNutrition,
        IReadOnlyList<SuefSustainabilityPressure.Material> OperationalInputs,
        IReadOnlyList<SuefSustainabilityPressure.Material> PhysicalMaintenance);

    internal static Reading Partition(SuefMilitaryUnitDefinition type,MilitaryUnitId unit,
        CivilizationId owner,IEnumerable<SuefSustainabilityPressure.Material> evidence)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(evidence);
        var needs=type.Needs.ToDictionary(n=>n.Item);
        if(needs.Count==0||needs.Values.Any(n=>n.PerTurnMicro==0UL||
            n.CausalUse is not (SuefMilitaryNeedUse.HumanNutrition or SuefMilitaryNeedUse.OperationalInput or SuefMilitaryNeedUse.PhysicalMaintenance)))
            throw new ArgumentException("Require explicitly classified unit needs.");
        var rows=evidence.OrderBy(m=>m.Item.Value).ToArray();
        if(rows.Length!=needs.Count||rows.Select(m=>m.Item).Distinct().Count()!=rows.Length||
            rows.Any(m=>m.Asset.MilitaryUnit!=unit||m.Asset.Owner!=owner||
                !needs.TryGetValue(m.Item,out var need)||m.DemandMicro!=need.PerTurnMicro||
                m.Denominator.Sign<=0||m.FulfilledNumerator.Sign<0||m.UnmetNumerator.Sign<0||
                m.FulfilledNumerator+m.UnmetNumerator!=m.Denominator))
            throw new ArgumentException("Require complete exact delivered evidence for one opening unit.");
        IReadOnlyList<SuefSustainabilityPressure.Material> Of(SuefMilitaryNeedUse use)
            =>Array.AsReadOnly(rows.Where(m=>needs[m.Item].CausalUse==use).ToArray());
        return new(Of(SuefMilitaryNeedUse.HumanNutrition),Of(SuefMilitaryNeedUse.OperationalInput),Of(SuefMilitaryNeedUse.PhysicalMaintenance));
    }
}
