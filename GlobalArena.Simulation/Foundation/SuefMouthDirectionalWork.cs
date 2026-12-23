using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Commercial work of an actual river-to-water midpoint link. The exposed run is already INSIDE the receiving radial
/// leg: replace that fraction of still-water work, never append it to the
/// full old sea half. Keep distance-scale calibration separate from this
/// reclassification. One inherited directional rate, no new capacity.</summary>
internal static class SuefMouthDirectionalWork
{
    // Explicit commercial accounting boundary. The ocean distance is
    // a rational fraction of the nominal receiving half; oceanic cost
    // remains symmetric. Round the entire link once, then assign the
    // rounded sea component and the conserved residual to the river.
    internal readonly record struct ShorelineSplit(ulong RiverDownHalfMicro,ulong RiverUpHalfMicro,
        ulong OceanHalfMicro,long OceanDistanceNumerator,long OceanDistanceDenominator)
    {
        internal ulong DownHalfMicro=>checked(RiverDownHalfMicro+OceanHalfMicro);
        internal ulong UpHalfMicro=>checked(RiverUpHalfMicro+OceanHalfMicro);
    }
    internal static ShorelineSplit SplitAtShoreline(SuefRiverMouthApproach.Reading approach,
        FoundationRiverDirectionalRate edge,ulong seaRate)
    {
        if(!approach.HasPositiveWater||approach.RadialRunMicro<=0||seaRate==0||
            edge.DownstreamUnitCostMicro==0||edge.UpstreamUnitCostMicro==0)
            throw new ArgumentException("Require a physical wet contact and positive rates.");
        if(!approach.RequiresContinuation)
            return new(edge.DownstreamUnitCostMicro,edge.UpstreamUnitCostMicro,seaRate,1,1);
        if(approach.CenterDepthSumRaw<=0)
            throw new ArgumentException("Require a resolved exposed approach.");
        long dry=approach.ExposedDropSumRaw,wet=approach.CenterDepthSumRaw,den=checked(dry+wet);
        static ulong Ceil(BigInteger n,BigInteger d)=>checked((ulong)((n+d-1)/d));
        BigInteger ocean=(BigInteger)seaRate*wet;
        ulong oceanRounded=Ceil(ocean,den);
        ulong River(ulong e)=>checked(e+Ceil((BigInteger)e*dry+ocean,den)-oceanRounded);
        return new(River(edge.DownstreamUnitCostMicro),
            River(edge.UpstreamUnitCostMicro),oceanRounded,wet,den);
    }
}
