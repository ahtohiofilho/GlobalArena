using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Central SUEF surviving-stock read. Historical funded project
/// totals remain untouched, including reservation and title provenance.
/// The explicit detached override is for read-only loss characterization;
/// normal callers use only the opening state's canonical ledger.</summary>
internal static class SuefCapitalRead
{
    internal static ulong Surviving(WorldState opening,SuefCapitalAssetKey asset,ulong commissioned,
        SuefSurvivingCapitalLedger? detached=null)
    {
        var ledger=detached??opening.SuefCapitalTracking;
        return ledger is null?commissioned:ledger.Read(asset,commissioned).SurvivingMoneyMicro;
    }

    internal static ulong Productive(WorldState opening,FoundationProductiveCapitalReading gross,
        SuefSurvivingCapitalLedger? detached=null)
    {
        if(gross.ReservedOwner is not { } owner)
        {
            if(gross.ActivatedCapitalMoneyMicro!=0UL)
                throw new InvalidOperationException("Commissioned productive capital requires title.");
            return 0UL;
        }
        return Surviving(opening,new(owner,gross.Target,null,null),gross.ActivatedCapitalMoneyMicro,detached);
    }
}
