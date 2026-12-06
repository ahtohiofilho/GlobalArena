using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>R245C continuous transverse resistance on all positive accumulated
/// runoff. Canonical visual and navigation thresholds have no role. The
/// logical edge length stays one. The reference multiplier is the existing
/// R244 multiplier, attained at the existing hydraulic reference flow.
/// Exact fixed-point quote; no arbitrary saturation or intra-turn feedback.</summary>
public static class FoundationRiverTransverseResistance
{
    public static ulong Apply(ulong terrestrialRate, long flowRaw, uint referenceMultiplier = 4U)
    {
        if (terrestrialRate == 0UL) throw new ArgumentOutOfRangeException(nameof(terrestrialRate));
        if (flowRaw < 0L) throw new ArgumentOutOfRangeException(nameof(flowRaw));
        if (referenceMultiplier < 2U) throw new ArgumentOutOfRangeException(nameof(referenceMultiplier));
        if (flowRaw == 0L) return terrestrialRate;
        BigInteger coefficient = (BigInteger)terrestrialRate * (referenceMultiplier - 1U);
        BigInteger increment = FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            coefficient * coefficient * flowRaw / FoundationSpillNavigation.NavigationReferenceFlowRaw);
        return checked((ulong)((BigInteger)terrestrialRate + increment));
    }
}
