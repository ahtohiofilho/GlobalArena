using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Book amount, not sale price or a claim of recoverable cash. Reuse
// commissioned historical cost less the exact native realized losses.
// Dormant assets retain their own title and surviving stock; pending
// projects are not productive assets and are excluded.
internal static class SuefTileFinalistCapital
{
    internal static BigInteger Read(WorldState state,CivilizationId owner)
    {
        if(!state.Civilizations.Civilizations.Contains(owner))
            throw new ArgumentException("Unknown capital owner.");
        if(state.SuefCapitalTracking is { } tracking&&tracking.SourceCycle!=state.Revision)
            throw new InvalidOperationException("Require same-close capital tracking.");
        var commissioned=SuefSurvivingCapitalLedger.Commissioned(state.Constructions,state.ProductiveInfrastructure);
        return commissioned.Where(p=>p.Key.Owner==owner).Aggregate(BigInteger.Zero,
            (sum,p)=>sum+(BigInteger)SuefCapitalRead.Surviving(state,p.Key,p.Value)*
                GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
    }
}
