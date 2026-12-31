using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Each indispensable input remains separate. The next movement/combat
// policy must define its actual use before composing these bounds.
internal static class SuefMilitaryOperatingReceipts
{
    internal sealed record Input(CommodityId Item,ulong DemandMicro,
        BigInteger FulfilledNumerator,BigInteger UnmetNumerator,BigInteger Denominator)
    {
        internal ulong Limit(ulong nominal)=>SuefOperatingInputAvailability.Limit(nominal,FulfilledNumerator,UnmetNumerator,Denominator);
    }

    internal sealed record Reading(ulong SourceCycle,bool HadOpeningClaim,IReadOnlyList<Input> Inputs);

    internal static Reading Read(ulong sourceCycle,SuefMilitaryUnitDefinition type,MilitaryUnitId unit,
        CivilizationId owner,bool openingClaim,IEnumerable<SuefSustainabilityPressure.Material> materials)
    {
        if(sourceCycle==0UL||!owner.IsValid)throw new ArgumentException("Require a real accepted close.");
        var rows=materials.ToArray();
        var needs=type.Needs.Where(n=>n.CausalUse==SuefMilitaryNeedUse.OperationalInput).OrderBy(n=>n.Item.Value).ToArray();
        if(type.Needs.Any(n=>n.CausalUse is not (SuefMilitaryNeedUse.HumanNutrition or SuefMilitaryNeedUse.OperationalInput or SuefMilitaryNeedUse.PhysicalMaintenance)))
            throw new ArgumentException("Require classified needs.");
        if(!openingClaim)
        {
            if(rows.Length!=0)throw new ArgumentException("Non-opening unit cannot have settled receipts.");
            // Explicit lack of prior receipts, not a grant of starting fuel.
            return new(sourceCycle,false,Array.AsReadOnly(needs.Select(n=>new Input(n.Item,n.PerTurnMicro,0,1,1)).ToArray()));
        }
        var partition=SuefMilitaryNeedCausality.Partition(type,unit,owner,rows);
        return new(sourceCycle,true,Array.AsReadOnly(partition.OperationalInputs.Select(m=>
            new Input(m.Item,checked((ulong)m.DemandMicro),m.FulfilledNumerator,m.UnmetNumerator,m.Denominator)).ToArray()));
    }
}
