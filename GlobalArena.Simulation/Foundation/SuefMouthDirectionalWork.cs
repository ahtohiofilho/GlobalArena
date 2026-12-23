using System.Numerics;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached comparison of the work of an actual river-to-water
/// midpoint link. The exposed run is already INSIDE the receiving radial
/// leg: replace that fraction of still-water work, never append it to the
/// full old sea half. Keep distance-scale calibration separate from this
/// reclassification. No authority, new capacity, history or active quote.</summary>
internal static class SuefMouthDirectionalWork
{
    internal readonly record struct Direction(ulong PreviousHalfMoneyMicro,
        ulong ReclassifiedHalfMoneyMicro,ulong MetricPreviousHalfMoneyMicro,
        ulong MetricReclassifiedHalfMoneyMicro);
    internal readonly record struct Reading(Direction Downstream,Direction Upstream,
        long EdgeRunMicro,long RadialRunMicro,long ExposedRunMicro,long WetRunMicro);

    internal static Reading Quote(SuefRiverMouthHydraulicPartition.Partition geometry,
        SuefRiverMouthApproach.Reading approach,FoundationRiverDirectionalRate previous,
        FoundationRiverDirectionalRate edge,FoundationRiverDirectionalRate mouth,ulong seaRate)
    {
        if(geometry.EdgeRunMicro<=0||approach.RadialRunMicro<=0||
            !approach.RequiresContinuation||!approach.HasPositiveWater||
            approach.ExposedRunMicro!=geometry.ExposedRunMicro||
            geometry.ExposedRunMicro<=0||geometry.ExposedRunMicro>=approach.RadialRunMicro||
            geometry.MouthHeadSumRaw!=approach.ExposedDropSumRaw||seaRate==0||
            previous.DownstreamUnitCostMicro==0||previous.UpstreamUnitCostMicro==0||
            edge.DownstreamUnitCostMicro==0||edge.UpstreamUnitCostMicro==0||
            mouth.DownstreamUnitCostMicro==0||mouth.UpstreamUnitCostMicro==0)
            throw new ArgumentException("Require a resolved positive approach and directional quotes.");
        // Do not use the rounded run to weight the rates. The exact
        // fraction follows directly from the signed own-bank depths.
        BigInteger dry=-(BigInteger)approach.CornerDepthSumRaw;
        BigInteger wet=approach.CenterDepthSumRaw;
        BigInteger denominator=dry+wet;
        static ulong Ceil(BigInteger n,BigInteger d)=>checked((ulong)((n+d-1)/d));
        Direction Work(ulong before,ulong corrected,ulong extension)
        {
            BigInteger radial=(BigInteger)extension*dry+(BigInteger)seaRate*wet;
            // Existing abstraction: one river half + one receiving half.
            // Exact fractional blend in the latter, rounded only once.
            ulong reclassified=Ceil((BigInteger)corrected*denominator+radial,denominator);
            // Separate metric diagnostic: normalized rate per GA unit,
            // half-money coordinates = 2*length*rate. The edge half has
            // run E/2, so its factor of two cancels. Both metric arms
            // use exactly the same physical midpoint-to-center distance.
            BigInteger scale=SuefGeometricCrossing.Scale;
            ulong metricBefore=Ceil((BigInteger)before*geometry.EdgeRunMicro+
                (BigInteger)2*seaRate*approach.RadialRunMicro,scale);
            ulong metricAfter=Ceil((BigInteger)corrected*geometry.EdgeRunMicro*denominator+
                (BigInteger)2*approach.RadialRunMicro*radial,scale*denominator);
            return new(checked(before+seaRate),reclassified,metricBefore,metricAfter);
        }
        return new(Work(previous.DownstreamUnitCostMicro,edge.DownstreamUnitCostMicro,mouth.DownstreamUnitCostMicro),
            Work(previous.UpstreamUnitCostMicro,edge.UpstreamUnitCostMicro,mouth.UpstreamUnitCostMicro),
            geometry.EdgeRunMicro,approach.RadialRunMicro,geometry.ExposedRunMicro,
            checked(approach.RadialRunMicro-geometry.ExposedRunMicro));
    }
}
